using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Domain;

namespace Syncora.Api.Shared;

public static class Queries
{
    public static IQueryable<TaskDto> SelectTaskDtos(this IQueryable<TaskItem> q, AppDbContext db, bool includeDescription = true) =>
        q.Select(t => new TaskDto(
            t.Id, t.ProjectId, t.BoardId, t.ColumnId, t.Number, t.Project.Key + "-" + t.Number, t.Title,
            includeDescription ? t.Description : null,
            t.Priority, t.DueDate, t.Rank,
            t.Assignees.Select(a => a.UserId).ToList(),
            t.Labels.Where(l => db.Labels.Any(x => x.Id == l.LabelId && x.ArchivedAt == null)).Select(l => l.LabelId).ToList(),
            db.Comments.Count(c => c.TaskId == t.Id && c.DeletedAt == null),
            t.CreatedBy, t.CreatedAt, t.UpdatedAt, t.CompletedAt, t.ArchivedAt, t.Version,
            new FieldVersionsDto(t.TitleVersion, t.DescriptionVersion, t.PriorityVersion, t.DueDateVersion, t.PositionVersion)));

    public static Task<TaskDto> TaskDtoAsync(AppDbContext db, Guid taskId, bool includeDescription = true) =>
        db.Tasks.AsNoTracking().Where(t => t.Id == taskId).SelectTaskDtos(db, includeDescription).SingleAsync();

    public static ColumnDto ToDto(this BoardColumn c) => new(c.Id, c.BoardId, c.Name, c.Category, c.Rank, c.WipLimit, c.ArchivedAt, c.Version);
    public static BoardDto ToDto(this Board b) => new(b.Id, b.ProjectId, b.Name, b.ArchivedAt, b.Version);
    public static LabelDto ToDto(this Label l) => new(l.Id, l.ProjectId, l.Name, l.Color, l.ArchivedAt);
    public static ProjectDto ToDto(this Project p) => new(p.Id, p.OrgId, p.Name, p.Key, p.Description, p.CreatedAt, p.ArchivedAt, p.Version, p.TaskSeq > 0);

    public static IQueryable<CommentDto> SelectCommentDtos(this IQueryable<Comment> q) =>
        q.Select(c => new CommentDto(c.Id, c.TaskId, c.AuthorId, c.Author.DisplayName, c.DeletedAt == null ? c.Body : null,
            c.CreatedAt, c.EditedAt, c.DeletedAt, c.Version, c.Mentions.Select(m => m.UserId).ToList()));

    /// <summary>Explicit members plus org Owners/Admins who have implicit access (BR-PROJ-005).</summary>
    public static async Task<List<MemberDto>> ProjectMembersAsync(AppDbContext db, Guid projectId)
    {
        var orgId = await db.Projects.Where(p => p.Id == projectId).Select(p => p.OrgId).SingleAsync();
        var explicitMembers = await db.ProjectMembers.Where(m => m.ProjectId == projectId)
            .Select(m => new { m.UserId, m.User.DisplayName, m.User.Email, m.User.AvatarColor, m.Role })
            .ToListAsync();
        var orgAdmins = await db.OrgMembers.Where(m => m.OrgId == orgId && (m.Role == OrgRole.Owner || m.Role == OrgRole.Admin))
            .Select(m => new { m.UserId, m.User.DisplayName, m.User.Email, m.User.AvatarColor })
            .ToListAsync();
        var result = explicitMembers.Select(m =>
        {
            var isAdmin = orgAdmins.Any(a => a.UserId == m.UserId);
            return new MemberDto(m.UserId, m.DisplayName, m.Email ?? "", m.AvatarColor, isAdmin ? ProjectRole.ProjectAdmin : m.Role, isAdmin ? "organization" : "project");
        }).ToList();
        result.AddRange(orgAdmins.Where(a => explicitMembers.All(m => m.UserId != a.UserId))
            .Select(a => new MemberDto(a.UserId, a.DisplayName, a.Email ?? "", a.AvatarColor, ProjectRole.ProjectAdmin, "organization")));
        return result.OrderBy(m => m.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static async Task<MemberDto?> MemberAsync(AppDbContext db, Guid projectId, Guid userId) =>
        (await ProjectMembersAsync(db, projectId)).FirstOrDefault(m => m.UserId == userId);
}
