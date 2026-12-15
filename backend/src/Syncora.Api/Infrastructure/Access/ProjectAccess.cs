using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Domain;

namespace Syncora.Api.Infrastructure.Access;

/// <summary>
/// Resolves the effective project role from the database (BR-AUTH-011/015). Resource ids are mapped to their
/// project server-side; ids supplied by the client are only used to locate.
/// </summary>
public sealed class ProjectAccess(AppDbContext db)
{
    public async Task<ProjectRole?> RoleAsync(Guid userId, Guid projectId)
    {
        var row = await (from p in db.Projects
                         where p.Id == projectId
                         select new
                         {
                             OrgRole = db.OrgMembers.Where(m => m.OrgId == p.OrgId && m.UserId == userId).Select(m => (OrgRole?)m.Role).FirstOrDefault(),
                             ProjectRole = db.ProjectMembers.Where(m => m.ProjectId == p.Id && m.UserId == userId).Select(m => (ProjectRole?)m.Role).FirstOrDefault(),
                         }).FirstOrDefaultAsync();
        return row is null ? null : EffectiveRole.Resolve(row.OrgRole, row.ProjectRole);
    }

    /// <summary>404 when the project is invisible to the user, 403 when the role is insufficient (BR-AUTH-014).</summary>
    public async Task<ProjectRole> RequireAsync(Guid userId, Guid projectId, ProjectRole min)
    {
        var role = await RoleAsync(userId, projectId) ?? throw ApiProblem.NotFound("Projeto");
        if (!((ProjectRole?)role).Satisfies(min)) throw ApiProblem.Forbidden();
        return role;
    }

    public async Task<OrgRole> RequireOrgAsync(Guid userId, Guid orgId, OrgRole min)
    {
        var role = await db.OrgMembers.Where(m => m.OrgId == orgId && m.UserId == userId).Select(m => (OrgRole?)m.Role).FirstOrDefaultAsync()
                   ?? throw ApiProblem.NotFound("Organização");
        if (role < min) throw ApiProblem.Forbidden();
        return role;
    }

    public async Task<HashSet<Guid>> UsersWithAccessAsync(Guid projectId)
    {
        var orgId = await db.Projects.Where(p => p.Id == projectId).Select(p => p.OrgId).SingleAsync();
        var admins = await db.OrgMembers.Where(m => m.OrgId == orgId && (m.Role == OrgRole.Owner || m.Role == OrgRole.Admin)).Select(m => m.UserId).ToListAsync();
        var members = await db.ProjectMembers.Where(m => m.ProjectId == projectId && db.OrgMembers.Any(o => o.OrgId == orgId && o.UserId == m.UserId))
            .Select(m => m.UserId).ToListAsync();
        return [.. admins, .. members];
    }

    public Task<Guid?> ProjectOfTaskAsync(Guid taskId) => db.Tasks.Where(t => t.Id == taskId).Select(t => (Guid?)t.ProjectId).FirstOrDefaultAsync();
    public Task<Guid?> ProjectOfColumnAsync(Guid columnId) => db.Columns.Where(c => c.Id == columnId).Select(c => (Guid?)c.ProjectId).FirstOrDefaultAsync();
    public Task<Guid?> ProjectOfBoardAsync(Guid boardId) => db.Boards.Where(b => b.Id == boardId).Select(b => (Guid?)b.ProjectId).FirstOrDefaultAsync();
    public Task<Guid?> ProjectOfCommentAsync(Guid commentId) => db.Comments.Where(c => c.Id == commentId).Select(c => (Guid?)c.ProjectId).FirstOrDefaultAsync();
    public Task<Guid?> ProjectOfLabelAsync(Guid labelId) => db.Labels.Where(l => l.Id == labelId).Select(l => (Guid?)l.ProjectId).FirstOrDefaultAsync();
}
