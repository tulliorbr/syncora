using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Modules.Boards;
using Syncora.Api.Modules.Projects;
using Syncora.Api.Shared;
using Syncora.Domain;

namespace Syncora.Api.Modules.Tasks;

public sealed record CreateTaskRequest(string? Title, string? Position, string? Description, string? Priority, DateOnly? DueDate,
    List<Guid>? AssigneeIds, List<Guid>? LabelIds);
public sealed record MoveTaskRequest(long BaseVersion, Guid ToColumnId, Guid? BeforeTaskId, Guid? AfterTaskId);

public static class TaskEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/columns/{columnId:guid}/tasks", async (Guid columnId, CreateTaskRequest req, CommandRunner runner) =>
            await runner.RunAsync("CreateTask", ctx => CreateTaskAsync(ctx, columnId, req), StatusCodes.Status201Created));

        api.MapGet("/tasks/{taskId:guid}", async (Guid taskId, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            var projectId = await access.ProjectOfTaskAsync(taskId) ?? throw ApiProblem.NotFound("Tarefa");
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            return Results.Json(await Queries.TaskDtoAsync(db, taskId), Json.Options);
        });

        api.MapGet("/projects/{projectId:guid}/tasks/by-number/{number:long}", async (Guid projectId, long number, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            var dto = await db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId && t.Number == number).SelectTaskDtos(db).SingleOrDefaultAsync()
                      ?? throw ApiProblem.NotFound("Tarefa");
            return Results.Json(dto, Json.Options);
        });

        api.MapPatch("/tasks/{taskId:guid}", async (Guid taskId, JsonElement body, CommandRunner runner) =>
            await runner.RunAsync("UpdateTask", ctx => UpdateTaskAsync(ctx, taskId, body)));

        api.MapPost("/tasks/{taskId:guid}/move", async (Guid taskId, MoveTaskRequest req, CommandRunner runner) =>
            await runner.RunAsync("MoveTask", ctx => MoveTaskAsync(ctx, taskId, req)));

        api.MapPut("/tasks/{taskId:guid}/assignees/{userId:guid}", (Guid taskId, Guid userId, CommandRunner runner) =>
            runner.RunAsync("AssignTask", ctx => SetAssigneeAsync(ctx, taskId, userId, add: true)));
        api.MapDelete("/tasks/{taskId:guid}/assignees/{userId:guid}", (Guid taskId, Guid userId, CommandRunner runner) =>
            runner.RunAsync("UnassignTask", ctx => SetAssigneeAsync(ctx, taskId, userId, add: false)));
        api.MapPut("/tasks/{taskId:guid}/labels/{labelId:guid}", (Guid taskId, Guid labelId, CommandRunner runner) =>
            runner.RunAsync("AddTaskLabel", ctx => SetLabelAsync(ctx, taskId, labelId, add: true)));
        api.MapDelete("/tasks/{taskId:guid}/labels/{labelId:guid}", (Guid taskId, Guid labelId, CommandRunner runner) =>
            runner.RunAsync("RemoveTaskLabel", ctx => SetLabelAsync(ctx, taskId, labelId, add: false)));

        api.MapPost("/tasks/{taskId:guid}/archive", (Guid taskId, CommandRunner runner) => runner.RunAsync("ArchiveTask", ctx => ArchiveAsync(ctx, taskId, true)));
        api.MapPost("/tasks/{taskId:guid}/restore", (Guid taskId, CommandRunner runner) => runner.RunAsync("RestoreTask", ctx => ArchiveAsync(ctx, taskId, false)));

        api.MapGet("/tasks/{taskId:guid}/activity", async (Guid taskId, string? cursor, int? limit, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            var projectId = await access.ProjectOfTaskAsync(taskId) ?? throw ApiProblem.NotFound("Tarefa");
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            return Results.Json(await ProjectEndpoints.ActivityPageAsync(db.ActivityEntries.Where(a => a.TaskId == taskId), cursor, limit), Json.Options);
        });

        api.MapGet("/projects/{projectId:guid}/tasks", TaskSearch.SearchAsync).RequireRateLimiting("search");
        LabelEndpoints.Map(api);
    }

    private static async Task<(TaskItem Task, Project Project)> LoadTaskForWriteAsync(CommandContext ctx, Guid taskId, bool allowArchivedTask = false)
    {
        var projectId = await ctx.Access.ProjectOfTaskAsync(taskId) ?? throw ApiProblem.NotFound("Tarefa");
        var (project, _) = await ctx.AuthorizeAsync(projectId, ProjectRole.Editor);
        var task = await ctx.Db.Tasks.Include(t => t.Assignees).Include(t => t.Labels).SingleAsync(t => t.Id == taskId);
        if (!allowArchivedTask && task.ArchivedAt is not null)
            throw ApiProblem.Conflict("TASK_ARCHIVED", "A tarefa foi arquivada.", new Dictionary<string, object?> { ["current"] = await Queries.TaskDtoAsync(ctx.Db, taskId) });
        return (task, project);
    }

    private static async Task<Mutation<TaskDto>> CreateTaskAsync(CommandContext ctx, Guid columnId, CreateTaskRequest req)
    {
        var projectId = await ctx.Access.ProjectOfColumnAsync(columnId) ?? throw ApiProblem.NotFound("Coluna");
        var (project, _) = await ctx.AuthorizeAsync(projectId, ProjectRole.Editor);
        var column = await ctx.Db.Columns.SingleAsync(c => c.Id == columnId);
        if (column.ArchivedAt is not null) throw ApiProblem.Conflict("COLUMN_ARCHIVED", "A coluna está arquivada.");
        var priority = req.Priority ?? "none";
        new Validator()
            .Text("title", req.Title, 1, Limits.TaskTitleMax)
            .Text("description", req.Description, 0, Limits.TaskDescriptionMax, required: false, singleLine: false)
            .Check(TaskPriority.All.Contains(priority), "priority", "Prioridade inválida.")
            .Check(req.Position is null or "top" or "bottom", "position", "Use top ou bottom.")
            .Check((req.AssigneeIds?.Count ?? 0) <= Limits.AssigneesPerTask, "assigneeIds", $"Máximo de {Limits.AssigneesPerTask} responsáveis.")
            .Check((req.LabelIds?.Count ?? 0) <= Limits.LabelsPerTask, "labelIds", $"Máximo de {Limits.LabelsPerTask} etiquetas.")
            .ThrowIfInvalid();

        var assignees = (req.AssigneeIds ?? []).Distinct().ToList();
        if (assignees.Count > 0)
        {
            var allowed = await ctx.Access.UsersWithAccessAsync(projectId);
            if (assignees.Any(a => !allowed.Contains(a))) throw ApiProblem.Unprocessable("NOT_PROJECT_MEMBER", "Responsável não é membro do projeto.");
        }
        var labels = (req.LabelIds ?? []).Distinct().ToList();
        if (labels.Count > 0 && await ctx.Db.Labels.CountAsync(l => labels.Contains(l.Id) && l.ProjectId == projectId && l.ArchivedAt == null) != labels.Count)
            throw ApiProblem.Unprocessable("INVALID_LABEL", "Etiqueta inválida.");

        var ranks = await ctx.Db.Tasks.Where(t => t.ColumnId == columnId && t.ArchivedAt == null).OrderBy(t => t.Rank).Select(t => t.Rank).ToListAsync();
        project.TaskSeq++;
        var task = new TaskItem
        {
            Id = Guid.CreateVersion7(), ProjectId = projectId, BoardId = column.BoardId, ColumnId = columnId, Number = project.TaskSeq,
            Title = req.Title!.Trim(), Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description,
            Priority = priority, DueDate = req.DueDate,
            Rank = req.Position == "top" ? Rank.Between(null, ranks.FirstOrDefault()) : Rank.Between(ranks.LastOrDefault(), null),
            CreatedBy = ctx.UserId, CreatedAt = ctx.Now, UpdatedAt = ctx.Now,
            CompletedAt = column.Category == ColumnCategory.Done ? ctx.Now : null,
            Assignees = assignees.Select(a => new TaskAssignee { UserId = a }).ToList(),
            Labels = labels.Select(l => new TaskLabel { LabelId = l }).ToList(),
        };
        ctx.Db.Tasks.Add(task);
        await ctx.Db.SaveChangesAsync();
        var dto = await Queries.TaskDtoAsync(ctx.Db, task.Id);
        var evt = ctx.Emit(projectId, "TaskCreated", "Task", task.Id, task.Version, new { task = dto },
            new ActivitySpec("task_created", task.Id, new { title = task.Title, column = column.Name }));
        await NotifyAssignedAsync(ctx, evt, project, task, assignees);
        return new Mutation<TaskDto>(dto, ctx.CurrentSeq(projectId));
    }

    private static async Task<Mutation<TaskDto>> UpdateTaskAsync(CommandContext ctx, Guid taskId, JsonElement body)
    {
        var (task, project) = await LoadTaskForWriteAsync(ctx, taskId);
        var v = new Validator();
        var baseVersion = Patch.Long(body, "baseVersion");
        v.Check(baseVersion is not null, "baseVersion", "Campo obrigatório.");

        var requested = new List<TaskField>();
        string? title = null, description = null, priority = null;
        DateOnly? dueDate = null;
        if (Patch.Has(body, "title", out var t)) { requested.Add(TaskField.Title); title = Patch.String(t, "title", v.Errors); v.Text("title", title, 1, Limits.TaskTitleMax); }
        if (Patch.Has(body, "description", out var d)) { requested.Add(TaskField.Description); description = Patch.String(d, "description", v.Errors); v.Text("description", description, 0, Limits.TaskDescriptionMax, required: false, singleLine: false); }
        if (Patch.Has(body, "priority", out var p)) { requested.Add(TaskField.Priority); priority = Patch.String(p, "priority", v.Errors); v.Check(priority is not null && TaskPriority.All.Contains(priority), "priority", "Prioridade inválida."); }
        if (Patch.Has(body, "dueDate", out var due))
        {
            requested.Add(TaskField.DueDate);
            var raw = Patch.String(due, "dueDate", v.Errors);
            if (raw is not null)
            {
                if (DateOnly.TryParseExact(raw, "yyyy-MM-dd", out var parsed)) dueDate = parsed;
                else v.Add("dueDate", "Data inválida (AAAA-MM-DD).");
            }
        }
        v.ThrowIfInvalid();

        // BR-TASK-010: conflict only when a requested group changed after the client's base version.
        var conflicts = ConflictDetector.Detect(task.FieldVersions, baseVersion!.Value, requested);
        if (conflicts.Count > 0) throw await VersionConflictAsync(ctx, task, conflicts);

        var changed = new List<TaskField>();
        var activity = new Dictionary<string, object?>();
        if (requested.Contains(TaskField.Title) && title!.Trim() != task.Title)
        {
            activity["title"] = new { from = task.Title, to = title.Trim() };
            task.Title = title.Trim();
            changed.Add(TaskField.Title);
        }
        var newDescription = string.IsNullOrWhiteSpace(description) ? null : description;
        if (requested.Contains(TaskField.Description) && newDescription != task.Description)
        {
            task.Description = newDescription;
            changed.Add(TaskField.Description);
            activity["description"] = true;
        }
        if (requested.Contains(TaskField.Priority) && priority != task.Priority)
        {
            activity["priority"] = new { from = task.Priority, to = priority };
            task.Priority = priority!;
            changed.Add(TaskField.Priority);
        }
        if (requested.Contains(TaskField.DueDate) && dueDate != task.DueDate)
        {
            activity["dueDate"] = new { from = task.DueDate, to = dueDate };
            task.DueDate = dueDate;
            changed.Add(TaskField.DueDate);
        }

        if (changed.Count == 0) return new Mutation<TaskDto>(await Queries.TaskDtoAsync(ctx.Db, taskId), ctx.CurrentSeq(project.Id)); // BR-TASK-011
        task.Touch(ctx.Now, [.. changed]);
        await ctx.Db.SaveChangesAsync();
        var dto = await Queries.TaskDtoAsync(ctx.Db, taskId);
        ctx.Emit(project.Id, "TaskUpdated", "Task", task.Id, task.Version, new { task = dto, changedFields = changed.Select(FieldName).ToArray() },
            new ActivitySpec("task_updated", task.Id, activity));
        return new Mutation<TaskDto>(dto, ctx.CurrentSeq(project.Id));
    }

    public static string FieldName(TaskField f) => f switch
    {
        TaskField.Title => "title",
        TaskField.Description => "description",
        TaskField.Priority => "priority",
        TaskField.DueDate => "dueDate",
        _ => "position",
    };

    private static async Task<Mutation<TaskDto>> MoveTaskAsync(CommandContext ctx, Guid taskId, MoveTaskRequest req)
    {
        var (task, project) = await LoadTaskForWriteAsync(ctx, taskId);
        if (ConflictDetector.Detect(task.FieldVersions, req.BaseVersion, [TaskField.Position]).Count > 0)
            throw await VersionConflictAsync(ctx, task, [TaskField.Position]);

        var target = await ctx.Db.Columns.SingleOrDefaultAsync(c => c.Id == req.ToColumnId)
                     ?? throw ApiProblem.Unprocessable("INVALID_POSITION", "Coluna de destino inválida.");
        if (target.BoardId != task.BoardId) throw ApiProblem.Unprocessable("INVALID_POSITION", "A coluna de destino pertence a outro quadro.");
        if (target.ArchivedAt is not null) throw ApiProblem.Conflict("COLUMN_ARCHIVED", "A coluna de destino está arquivada.");

        var siblings = await ctx.Db.Tasks.Where(t => t.ColumnId == target.Id && t.ArchivedAt == null && t.Id != task.Id)
            .OrderBy(t => t.Rank).ThenBy(t => t.Id).Select(t => new { t.Id, t.Rank }).ToListAsync();
        var ordered = siblings.Select(s => (s.Id, s.Rank)).ToList();

        // BR-TASK-024: same column and same relative position is a no-op.
        if (target.Id == task.ColumnId && (req.AfterTaskId is not null || req.BeforeTaskId is not null))
        {
            Guid? currentAfter = ordered.Where(s => string.CompareOrdinal(s.Rank, task.Rank) < 0).Select(s => (Guid?)s.Id).LastOrDefault();
            Guid? currentBefore = ordered.Where(s => string.CompareOrdinal(s.Rank, task.Rank) > 0).Select(s => (Guid?)s.Id).FirstOrDefault();
            if ((req.AfterTaskId is null || req.AfterTaskId == currentAfter) && (req.BeforeTaskId is null || req.BeforeTaskId == currentBefore))
                return new Mutation<TaskDto>(await Queries.TaskDtoAsync(ctx.Db, taskId), ctx.CurrentSeq(project.Id));
        }

        var fromColumnId = task.ColumnId;
        var fromColumn = fromColumnId == target.Id ? target : await ctx.Db.Columns.SingleAsync(c => c.Id == fromColumnId);
        var rank = BoardEndpoints.PlaceBetween(ordered, req.AfterTaskId, req.BeforeTaskId, "tarefa");
        task.ColumnId = target.Id;
        task.Rank = rank;
        if (target.Category == ColumnCategory.Done) task.CompletedAt ??= ctx.Now;
        else task.CompletedAt = null;
        task.Touch(ctx.Now, TaskField.Position);
        await ctx.Db.SaveChangesAsync();

        var dto = await Queries.TaskDtoAsync(ctx.Db, taskId);
        ctx.Emit(project.Id, "TaskMoved", "Task", task.Id, task.Version, new { task = dto, fromColumnId },
            fromColumnId == target.Id ? null : new ActivitySpec("task_moved", task.Id, new { from = fromColumn.Name, to = target.Name }));

        if (rank.Length > Rank.RebalanceThreshold) await RebalanceAsync(ctx, project.Id, target.Id);
        return new Mutation<TaskDto>(await Queries.TaskDtoAsync(ctx.Db, taskId), ctx.CurrentSeq(project.Id));
    }

    /// <summary>ADR-006: rewrites the ranks of a column evenly; entity versions are not bumped (ordering only).</summary>
    private static async Task RebalanceAsync(CommandContext ctx, Guid projectId, Guid columnId)
    {
        var tasks = await ctx.Db.Tasks.Where(t => t.ColumnId == columnId && t.ArchivedAt == null).OrderBy(t => t.Rank).ThenBy(t => t.Id).ToListAsync();
        var ranks = Rank.Spread(tasks.Count);
        for (var i = 0; i < tasks.Count; i++) tasks[i].Rank = ranks[i];
        await ctx.Db.SaveChangesAsync();
        ctx.Emit(projectId, "ColumnTasksRebalanced", "Column", columnId, null,
            new { columnId, ranks = tasks.Select(t => new { taskId = t.Id, rank = t.Rank }).ToList() });
    }

    private static async Task<Mutation<TaskDto>> SetAssigneeAsync(CommandContext ctx, Guid taskId, Guid userId, bool add)
    {
        var (task, project) = await LoadTaskForWriteAsync(ctx, taskId);
        var present = task.Assignees.Any(a => a.UserId == userId);
        if (present == add) return new Mutation<TaskDto>(await Queries.TaskDtoAsync(ctx.Db, taskId), ctx.CurrentSeq(project.Id));
        if (add)
        {
            if (!(await ctx.Access.UsersWithAccessAsync(project.Id)).Contains(userId))
                throw ApiProblem.Unprocessable("NOT_PROJECT_MEMBER", "O usuário não é membro do projeto.");
            if (task.Assignees.Count >= Limits.AssigneesPerTask) throw ApiProblem.Unprocessable("LIMIT_REACHED", $"Máximo de {Limits.AssigneesPerTask} responsáveis.");
            task.Assignees.Add(new TaskAssignee { TaskId = task.Id, UserId = userId });
        }
        else
        {
            task.Assignees.RemoveAll(a => a.UserId == userId);
        }
        task.Touch(ctx.Now);
        await ctx.Db.SaveChangesAsync();
        var dto = await Queries.TaskDtoAsync(ctx.Db, taskId);
        Guid[] addedIds = add ? [userId] : [];
        Guid[] removedIds = add ? [] : [userId];
        var evt = ctx.Emit(project.Id, "TaskAssigneesChanged", "Task", task.Id, task.Version,
            new { task = dto, added = addedIds, removed = removedIds },
            new ActivitySpec(add ? "assignee_added" : "assignee_removed", task.Id, new { userId }));
        if (add) await NotifyAssignedAsync(ctx, evt, project, task, [userId]);
        return new Mutation<TaskDto>(dto, ctx.CurrentSeq(project.Id));
    }

    private static async Task NotifyAssignedAsync(CommandContext ctx, ProjectEvent evt, Project project, TaskItem task, IReadOnlyList<Guid> users)
    {
        if (users.Count == 0) return;
        var access = await ctx.Access.UsersWithAccessAsync(project.Id);
        var recipients = NotificationRules.Resolve(ctx.Actor.UserId, users.Select(u => (u, NotificationType.TaskAssigned)), access.Contains);
        ctx.Notify(evt, recipients, new
        {
            actorName = ctx.Actor.DisplayName, taskId = task.Id, taskNumber = task.Number, taskKey = $"{project.Key}-{task.Number}",
            taskTitle = task.Title, projectId = project.Id, projectKey = project.Key, orgId = project.OrgId,
        });
    }

    private static async Task<Mutation<TaskDto>> SetLabelAsync(CommandContext ctx, Guid taskId, Guid labelId, bool add)
    {
        var (task, project) = await LoadTaskForWriteAsync(ctx, taskId);
        var present = task.Labels.Any(l => l.LabelId == labelId);
        if (present == add) return new Mutation<TaskDto>(await Queries.TaskDtoAsync(ctx.Db, taskId), ctx.CurrentSeq(project.Id));
        if (add)
        {
            if (!await ctx.Db.Labels.AnyAsync(l => l.Id == labelId && l.ProjectId == project.Id && l.ArchivedAt == null))
                throw ApiProblem.Unprocessable("INVALID_LABEL", "Etiqueta inválida.");
            var activeCount = await ctx.Db.TaskLabels.CountAsync(tl => tl.TaskId == task.Id && ctx.Db.Labels.Any(l => l.Id == tl.LabelId && l.ArchivedAt == null));
            if (activeCount >= Limits.LabelsPerTask) throw ApiProblem.Unprocessable("LIMIT_REACHED", $"Máximo de {Limits.LabelsPerTask} etiquetas.");
            task.Labels.Add(new TaskLabel { TaskId = task.Id, LabelId = labelId });
        }
        else
        {
            task.Labels.RemoveAll(l => l.LabelId == labelId);
        }
        task.Touch(ctx.Now);
        await ctx.Db.SaveChangesAsync();
        var dto = await Queries.TaskDtoAsync(ctx.Db, taskId);
        Guid[] addedIds = add ? [labelId] : [];
        Guid[] removedIds = add ? [] : [labelId];
        ctx.Emit(project.Id, "TaskLabelsChanged", "Task", task.Id, task.Version, new { task = dto, added = addedIds, removed = removedIds },
            new ActivitySpec(add ? "label_added" : "label_removed", task.Id, new { labelId }));
        return new Mutation<TaskDto>(dto, ctx.CurrentSeq(project.Id));
    }

    private static async Task<Mutation<TaskDto>> ArchiveAsync(CommandContext ctx, Guid taskId, bool archive)
    {
        var (task, project) = await LoadTaskForWriteAsync(ctx, taskId, allowArchivedTask: true);
        if ((task.ArchivedAt is not null) == archive)
            return new Mutation<TaskDto>(await Queries.TaskDtoAsync(ctx.Db, taskId), ctx.CurrentSeq(project.Id)); // BR-TASK-030
        if (archive)
        {
            task.ArchivedAt = ctx.Now;
        }
        else
        {
            // BR-TASK-031: original column if active, else the first active column of the board; rank at the end.
            var column = await ctx.Db.Columns.SingleAsync(c => c.Id == task.ColumnId);
            if (column.ArchivedAt is not null)
                column = await ctx.Db.Columns.Where(c => c.BoardId == task.BoardId && c.ArchivedAt == null).OrderBy(c => c.Rank).FirstAsync();
            var last = await ctx.Db.Tasks.Where(t => t.ColumnId == column.Id && t.ArchivedAt == null)
                .OrderByDescending(t => t.Rank).Select(t => t.Rank).FirstOrDefaultAsync();
            task.ColumnId = column.Id;
            task.Rank = Rank.Between(last, null);
            task.CompletedAt = column.Category == ColumnCategory.Done ? task.CompletedAt ?? ctx.Now : null;
            task.ArchivedAt = null;
        }
        task.Touch(ctx.Now, TaskField.Position);
        await ctx.Db.SaveChangesAsync();
        var dto = await Queries.TaskDtoAsync(ctx.Db, taskId);
        ctx.Emit(project.Id, archive ? "TaskArchived" : "TaskRestored", "Task", task.Id, task.Version, new { task = dto },
            new ActivitySpec(archive ? "task_archived" : "task_restored", task.Id));
        return new Mutation<TaskDto>(dto, ctx.CurrentSeq(project.Id));
    }

    private static async Task<ApiProblem> VersionConflictAsync(CommandContext ctx, TaskItem task, IReadOnlyList<TaskField> fields)
    {
        var lastBy = await ctx.Db.ProjectEvents.AsNoTracking()
            .Where(e => e.ResourceId == task.Id && e.ProjectId == task.ProjectId).OrderByDescending(e => e.Seq)
            .Select(e => new { e.ActorId, e.ActorName }).FirstOrDefaultAsync();
        return ApiProblem.Conflict("VERSION_CONFLICT", "A tarefa foi alterada por outra pessoa.", new Dictionary<string, object?>
        {
            ["conflictingFields"] = fields.Select(FieldName).ToArray(),
            ["current"] = await Queries.TaskDtoAsync(ctx.Db, task.Id),
            ["lastModifiedBy"] = lastBy is null ? null : new { userId = lastBy.ActorId, displayName = lastBy.ActorName },
        });
    }
}
