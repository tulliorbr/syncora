using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Shared;
using Syncora.Domain;

namespace Syncora.Api.Modules.Collaboration;

public sealed record CommentRequest(string? Body, long? BaseVersion);

/// <summary>FR-CMT-001..006 / BR-CMT-001..006.</summary>
public static class CommentEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/tasks/{taskId:guid}/comments", async (Guid taskId, string? cursor, int? limit, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            var projectId = await access.ProjectOfTaskAsync(taskId) ?? throw ApiProblem.NotFound("Tarefa");
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            var take = Cursor.Limit(limit, 30);
            // Newest page first ("load older" walks backwards); items are returned in chronological order.
            var query = db.Comments.AsNoTracking().Where(c => c.TaskId == taskId);
            if (Cursor.Decode(cursor) is var (at, id))
                query = query.Where(c => c.CreatedAt < at || (c.CreatedAt == at && c.Id.CompareTo(id) < 0));
            var rows = await query.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Take(take + 1).SelectCommentDtos().ToListAsync();
            var page = rows.Take(take).ToList();
            var next = rows.Count > take ? Cursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;
            page.Reverse();
            return Results.Json(new Page<CommentDto>(page, next), Json.Options);
        });

        api.MapPost("/tasks/{taskId:guid}/comments", async (Guid taskId, CommentRequest req, CommandRunner runner) =>
            await runner.RunAsync("AddComment", async ctx =>
            {
                var projectId = await ctx.Access.ProjectOfTaskAsync(taskId) ?? throw ApiProblem.NotFound("Tarefa");
                var (project, _) = await ctx.AuthorizeAsync(projectId, ProjectRole.Editor);
                var task = await ctx.Db.Tasks.Include(t => t.Assignees).SingleAsync(t => t.Id == taskId);
                if (task.ArchivedAt is not null) throw ApiProblem.Conflict("TASK_ARCHIVED", "A tarefa foi arquivada.");
                new Validator().Text("body", req.Body, 1, Limits.CommentBodyMax, singleLine: false).ThrowIfInvalid();

                var withAccess = await ctx.Access.UsersWithAccessAsync(projectId);
                var mentions = MentionParser.Parse(req.Body).Where(withAccess.Contains).ToList(); // BR-CMT-002
                var comment = new Comment
                {
                    Id = Guid.CreateVersion7(), TaskId = taskId, ProjectId = projectId, AuthorId = ctx.UserId, Body = req.Body, CreatedAt = ctx.Now,
                    Mentions = mentions.Select(m => new CommentMention { UserId = m }).ToList(),
                };
                ctx.Db.Comments.Add(comment);
                await ctx.Db.SaveChangesAsync();
                var dto = await ctx.Db.Comments.Where(c => c.Id == comment.Id).SelectCommentDtos().SingleAsync();
                var count = await CountAsync(ctx.Db, taskId);
                var evt = ctx.Emit(projectId, "CommentAdded", "Comment", comment.Id, comment.Version, new { comment = dto, taskId, commentCount = count },
                    new ActivitySpec("comment_added", taskId, new { commentId = comment.Id }));

                var candidates = mentions.Select(m => (m, NotificationType.Mentioned))
                    .Concat(task.Assignees.Select(a => (a.UserId, NotificationType.CommentOnAssignedTask)));
                ctx.Notify(evt, NotificationRules.Resolve(ctx.UserId, candidates, withAccess.Contains), NotificationData(ctx, project, task, comment));
                return new Mutation<CommentDto>(dto, ctx.CurrentSeq(projectId));
            }, StatusCodes.Status201Created));

        api.MapPatch("/comments/{commentId:guid}", async (Guid commentId, CommentRequest req, CommandRunner runner) =>
            await runner.RunAsync("EditComment", async ctx =>
            {
                var (comment, project, task) = await LoadAsync(ctx, commentId);
                if (comment.AuthorId != ctx.UserId) throw ApiProblem.Forbidden("Só o autor pode editar o comentário.");
                if (comment.DeletedAt is not null) throw ApiProblem.Conflict("COMMENT_DELETED", "O comentário foi removido.");
                new Validator().Text("body", req.Body, 1, Limits.CommentBodyMax, singleLine: false)
                    .Check(req.BaseVersion is not null, "baseVersion", "Campo obrigatório.").ThrowIfInvalid();
                if (req.BaseVersion != comment.Version)
                    throw ApiProblem.Conflict("VERSION_CONFLICT", "O comentário foi alterado em outra sessão.",
                        new Dictionary<string, object?> { ["current"] = await ctx.Db.Comments.Where(c => c.Id == commentId).SelectCommentDtos().SingleAsync() });
                if (req.Body == comment.Body)
                    return new Mutation<CommentDto>(await ctx.Db.Comments.Where(c => c.Id == commentId).SelectCommentDtos().SingleAsync(), ctx.CurrentSeq(project.Id));

                var withAccess = await ctx.Access.UsersWithAccessAsync(project.Id);
                var previous = comment.Mentions.Select(m => m.UserId).ToHashSet();
                var mentions = MentionParser.Parse(req.Body).Where(withAccess.Contains).ToList();
                comment.Body = req.Body;
                comment.EditedAt = ctx.Now;
                comment.Version++;
                comment.Mentions.RemoveAll(m => !mentions.Contains(m.UserId));
                foreach (var m in mentions.Where(m => !previous.Contains(m))) comment.Mentions.Add(new CommentMention { CommentId = comment.Id, UserId = m });
                await ctx.Db.SaveChangesAsync();
                var dto = await ctx.Db.Comments.Where(c => c.Id == commentId).SelectCommentDtos().SingleAsync();
                var evt = ctx.Emit(project.Id, "CommentEdited", "Comment", comment.Id, comment.Version,
                    new { comment = dto, taskId = comment.TaskId, commentCount = await CountAsync(ctx.Db, comment.TaskId) });
                // BR-CMT-003: only new mentions notify.
                var newMentions = mentions.Where(m => !previous.Contains(m)).Select(m => (m, NotificationType.Mentioned));
                ctx.Notify(evt, NotificationRules.Resolve(ctx.UserId, newMentions, withAccess.Contains), NotificationData(ctx, project, task, comment));
                return new Mutation<CommentDto>(dto, ctx.CurrentSeq(project.Id));
            }));

        api.MapDelete("/comments/{commentId:guid}", async (Guid commentId, CommandRunner runner) =>
            await runner.RunAsync("DeleteComment", async ctx =>
            {
                var (comment, project, _) = await LoadAsync(ctx, commentId);
                var role = await ctx.Access.RequireAsync(ctx.UserId, project.Id, ProjectRole.Editor);
                if (comment.AuthorId != ctx.UserId && role != ProjectRole.ProjectAdmin) throw ApiProblem.Forbidden();
                if (comment.DeletedAt is null)
                {
                    comment.DeletedAt = ctx.Now;
                    comment.Body = null;
                    comment.Version++;
                    await ctx.Db.SaveChangesAsync();
                    var dto = await ctx.Db.Comments.Where(c => c.Id == commentId).SelectCommentDtos().SingleAsync();
                    ctx.Emit(project.Id, "CommentDeleted", "Comment", comment.Id, comment.Version,
                        new { comment = dto, taskId = comment.TaskId, commentCount = await CountAsync(ctx.Db, comment.TaskId) },
                        new ActivitySpec("comment_deleted", comment.TaskId, new { commentId }));
                }
                return new Mutation<CommentDto>(await ctx.Db.Comments.Where(c => c.Id == commentId).SelectCommentDtos().SingleAsync(), ctx.CurrentSeq(project.Id));
            }));
    }

    private static Task<int> CountAsync(AppDbContext db, Guid taskId) => db.Comments.CountAsync(c => c.TaskId == taskId && c.DeletedAt == null);

    private static object NotificationData(CommandContext ctx, Project project, TaskItem task, Comment comment) => new
    {
        actorName = ctx.Actor.DisplayName,
        taskId = task.Id,
        taskNumber = task.Number,
        taskKey = $"{project.Key}-{task.Number}",
        taskTitle = task.Title,
        projectId = project.Id,
        projectKey = project.Key,
        orgId = project.OrgId,
        commentId = comment.Id,
        excerpt = Excerpt(comment.Body),
    };

    /// <summary>BR-NOTIF-005: 140-char plain excerpt with mention tokens rendered as @Name.</summary>
    public static string Excerpt(string? body)
    {
        if (body is null) return "";
        var plain = System.Text.RegularExpressions.Regex.Replace(body, @"@\[([^\]]+)\]\([0-9a-fA-F-]{36}\)", "@$1");
        plain = plain.Replace('\n', ' ').Replace('\r', ' ');
        return plain.Length <= 140 ? plain : plain[..139] + "…";
    }

    private static async Task<(Comment Comment, Project Project, TaskItem Task)> LoadAsync(CommandContext ctx, Guid commentId)
    {
        var projectId = await ctx.Access.ProjectOfCommentAsync(commentId) ?? throw ApiProblem.NotFound("Comentário");
        var (project, _) = await ctx.AuthorizeAsync(projectId, ProjectRole.Editor);
        var comment = await ctx.Db.Comments.Include(c => c.Mentions).SingleAsync(c => c.Id == commentId);
        var task = await ctx.Db.Tasks.SingleAsync(t => t.Id == comment.TaskId);
        if (task.ArchivedAt is not null) throw ApiProblem.Conflict("TASK_ARCHIVED", "A tarefa foi arquivada.");
        return (comment, project, task);
    }
}
