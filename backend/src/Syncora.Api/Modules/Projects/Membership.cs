using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Realtime;
using Syncora.Api.Shared;
using Syncora.Domain;

namespace Syncora.Api.Modules.Projects;

/// <summary>Shared membership side effects (FR-ORG-012, FR-PROJ-010/012, BR-TASK-005).</summary>
public static class Membership
{
    /// <summary>
    /// Removes a user's access to a locked project: deletes the explicit membership, unassigns their tasks (one
    /// TaskAssigneesChanged per task, system actor), emits MemberLeftProject and revokes live connections after commit.
    /// </summary>
    public static async Task RevokeAsync(CommandContext ctx, Guid projectId, Guid userId)
    {
        var member = await ctx.Db.ProjectMembers.SingleOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId);
        if (member is not null) ctx.Db.ProjectMembers.Remove(member);

        var assignments = await ctx.Db.TaskAssignees
            .Where(a => a.UserId == userId && ctx.Db.Tasks.Any(t => t.Id == a.TaskId && t.ProjectId == projectId))
            .ToListAsync();
        ctx.Db.TaskAssignees.RemoveRange(assignments);
        var taskIds = assignments.Select(a => a.TaskId).ToList();
        if (taskIds.Count > 0)
        {
            var tasks = await ctx.Db.Tasks.Where(t => taskIds.Contains(t.Id)).ToListAsync();
            foreach (var t in tasks) t.Touch(ctx.Now);
            await ctx.Db.SaveChangesAsync();
            foreach (var t in tasks)
            {
                var dto = await Queries.TaskDtoAsync(ctx.Db, t.Id, includeDescription: true);
                ctx.Emit(projectId, "TaskAssigneesChanged", "Task", t.Id, t.Version, new { task = dto, added = Array.Empty<Guid>(), removed = new[] { userId } },
                    new ActivitySpec("assignee_removed", t.Id, new { userId }), Actor.System);
            }
        }
        else
        {
            await ctx.Db.SaveChangesAsync();
        }

        ctx.Emit(projectId, "MemberLeftProject", "Member", userId, null, new { userId });
        ctx.AfterCommit(sp => sp.GetRequiredService<RealtimeAccessControl>().RevokeProjectAsync(userId, projectId));
    }

    public static async Task GrantAsync(CommandContext ctx, Guid projectId, Guid userId, ProjectRole role, bool notify)
    {
        var existing = await ctx.Db.ProjectMembers.SingleOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId);
        if (existing is not null)
        {
            if (existing.Role == role) return;
            existing.Role = role;
            await ctx.Db.SaveChangesAsync();
            var changed = await Queries.MemberAsync(ctx.Db, projectId, userId);
            ctx.Emit(projectId, "MemberRoleChanged", "Member", userId, null, new { member = changed });
            return;
        }
        var count = await ctx.Db.ProjectMembers.CountAsync(m => m.ProjectId == projectId);
        if (count >= Limits.MembersPerProject) throw Infrastructure.Http.ApiProblem.Conflict("LIMIT_REACHED", "Limite de membros do projeto atingido.");
        ctx.Db.ProjectMembers.Add(new Infrastructure.Persistence.ProjectMember { ProjectId = projectId, UserId = userId, Role = role, JoinedAt = ctx.Now });
        await ctx.Db.SaveChangesAsync();
        var dto = await Queries.MemberAsync(ctx.Db, projectId, userId);
        var evt = ctx.Emit(projectId, "MemberJoinedProject", "Member", userId, null, new { member = dto });
        if (notify && ctx.Actor.UserId != userId)
        {
            var project = await ctx.Db.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId);
            ctx.Notify(evt, new Dictionary<Guid, NotificationType> { [userId] = NotificationType.AddedToProject },
                new { actorName = ctx.Actor.DisplayName, projectName = project.Name, projectKey = project.Key, orgId = project.OrgId });
        }
    }
}
