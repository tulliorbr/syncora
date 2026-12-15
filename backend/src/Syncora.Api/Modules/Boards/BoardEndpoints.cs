using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Modules.Projects;
using Syncora.Api.Shared;
using Syncora.Domain;

namespace Syncora.Api.Modules.Boards;

public sealed record NameRequest(string? Name, long? ExpectedVersion);
public sealed record CreateColumnRequest(string? Name, string? Category, int? WipLimit);
public sealed record MoveColumnRequest(long ExpectedVersion, Guid? BeforeColumnId, Guid? AfterColumnId);
public sealed record BoardSnapshot(BoardDto Board, IReadOnlyList<ColumnDto> Columns, IReadOnlyList<TaskDto> Tasks, IReadOnlyList<LabelDto> Labels,
    IReadOnlyList<MemberDto> Members, ProjectDto Project, ProjectRole MyRole, long Seq, bool Truncated);

public static class BoardEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/projects/{projectId:guid}/boards", async (Guid projectId, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            var boards = await db.Boards.AsNoTracking().Where(b => b.ProjectId == projectId).OrderBy(b => b.CreatedAt).ToListAsync();
            return Results.Json(boards.Select(b => b.ToDto()), Json.Options);
        });

        api.MapPost("/projects/{projectId:guid}/boards", async (Guid projectId, NameRequest req, CommandRunner runner) =>
            await runner.RunAsync("CreateBoard", async ctx =>
            {
                await ctx.AuthorizeAsync(projectId, ProjectRole.ProjectAdmin);
                new Validator().Text("name", req.Name, 1, Limits.BoardNameMax).ThrowIfInvalid();
                if (await ctx.Db.Boards.CountAsync(b => b.ProjectId == projectId && b.ArchivedAt == null) >= Limits.BoardsPerProject)
                    throw ApiProblem.Conflict("LIMIT_REACHED", "Limite de quadros ativos atingido.");
                var board = ProjectEndpoints.CreateDefaultBoard(ctx.Db, projectId, req.Name!.Trim(), ctx.Now);
                await ctx.Db.SaveChangesAsync();
                ctx.Emit(projectId, "BoardCreated", "Board", board.Id, board.Version, new { board = board.ToDto() });
                var columns = await ctx.Db.Columns.Where(c => c.BoardId == board.Id).OrderBy(c => c.Rank).ToListAsync();
                foreach (var c in columns) ctx.Emit(projectId, "ColumnCreated", "Column", c.Id, c.Version, new { column = c.ToDto() });
                return new Mutation<BoardDto>(board.ToDto(), ctx.CurrentSeq(projectId));
            }, StatusCodes.Status201Created));

        // FR-BOARD-006: consistent snapshot — seq and data read in the same REPEATABLE READ transaction.
        api.MapGet("/boards/{boardId:guid}", async (Guid boardId, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            var projectId = await access.ProjectOfBoardAsync(boardId) ?? throw ApiProblem.NotFound("Quadro");
            var role = await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
            var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId);
            var board = await db.Boards.AsNoTracking().SingleAsync(b => b.Id == boardId);
            var columns = await db.Columns.AsNoTracking().Where(c => c.BoardId == boardId && c.ArchivedAt == null).OrderBy(c => c.Rank).ThenBy(c => c.Id).ToListAsync();
            var tasks = await db.Tasks.AsNoTracking().Where(t => t.BoardId == boardId && t.ArchivedAt == null)
                .OrderBy(t => t.Rank).ThenBy(t => t.Id).Take(Limits.SnapshotTaskLimit + 1)
                .SelectTaskDtos(db, includeDescription: false).ToListAsync();
            var labels = await db.Labels.AsNoTracking().Where(l => l.ProjectId == projectId && l.ArchivedAt == null).OrderBy(l => l.Name).ToListAsync();
            var members = await Queries.ProjectMembersAsync(db, projectId);
            await tx.CommitAsync();
            var truncated = tasks.Count > Limits.SnapshotTaskLimit;
            return Results.Json(new BoardSnapshot(board.ToDto(), columns.Select(c => c.ToDto()).ToList(), tasks.Take(Limits.SnapshotTaskLimit).ToList(),
                labels.Select(l => l.ToDto()).ToList(), members, project.ToDto(), role, project.EventSeq, truncated), Json.Options);
        });

        api.MapPatch("/boards/{boardId:guid}", async (Guid boardId, NameRequest req, CommandRunner runner) =>
            await runner.RunAsync("RenameBoard", async ctx =>
            {
                var (board, projectId) = await LoadBoardAsync(ctx, boardId);
                new Validator().Text("name", req.Name, 1, Limits.BoardNameMax).ThrowIfInvalid();
                CheckVersion(req.ExpectedVersion, board.Version, board.ToDto());
                if (board.Name != req.Name!.Trim())
                {
                    board.Name = req.Name.Trim();
                    board.Version++;
                    ctx.Emit(projectId, "BoardRenamed", "Board", board.Id, board.Version, new { board = board.ToDto() });
                }
                return new Mutation<BoardDto>(board.ToDto(), ctx.CurrentSeq(projectId));
            }));

        api.MapPost("/boards/{boardId:guid}/archive", (Guid boardId, CommandRunner runner) => SetBoardArchived(runner, boardId, true));
        api.MapPost("/boards/{boardId:guid}/restore", (Guid boardId, CommandRunner runner) => SetBoardArchived(runner, boardId, false));

        // ----- columns -----
        api.MapPost("/boards/{boardId:guid}/columns", async (Guid boardId, CreateColumnRequest req, CommandRunner runner) =>
            await runner.RunAsync("CreateColumn", async ctx =>
            {
                var (board, projectId) = await LoadBoardAsync(ctx, boardId);
                var category = req.Category ?? ColumnCategory.Todo;
                new Validator()
                    .Text("name", req.Name, 1, Limits.ColumnNameMax)
                    .Check(ColumnCategory.All.Contains(category), "category", "Categoria inválida.")
                    .Check(req.WipLimit is null or >= Limits.WipMin and <= Limits.WipMax, "wipLimit", "Limite WIP entre 1 e 999.")
                    .ThrowIfInvalid();
                var active = await ctx.Db.Columns.Where(c => c.BoardId == board.Id && c.ArchivedAt == null).OrderBy(c => c.Rank).Select(c => c.Rank).ToListAsync();
                if (active.Count >= Limits.ColumnsPerBoard) throw ApiProblem.Conflict("LIMIT_REACHED", "Limite de colunas atingido.");
                var column = new BoardColumn
                {
                    Id = Guid.CreateVersion7(), BoardId = board.Id, ProjectId = projectId, Name = req.Name!.Trim(), Category = category,
                    WipLimit = req.WipLimit, Rank = Rank.Between(active.LastOrDefault(), null),
                };
                ctx.Db.Columns.Add(column);
                ctx.Emit(projectId, "ColumnCreated", "Column", column.Id, column.Version, new { column = column.ToDto() });
                return new Mutation<ColumnDto>(column.ToDto(), ctx.CurrentSeq(projectId));
            }, StatusCodes.Status201Created));

        api.MapPatch("/columns/{columnId:guid}", async (Guid columnId, JsonElement body, CommandRunner runner) =>
            await runner.RunAsync("UpdateColumn", async ctx =>
            {
                var (column, projectId) = await LoadColumnAsync(ctx, columnId);
                CheckVersion(Patch.Long(body, "expectedVersion"), column.Version, column.ToDto(), required: true);
                var v = new Validator();
                var changed = false;
                var categoryChanged = false;
                if (Patch.Has(body, "name", out var n))
                {
                    var name = Patch.String(n, "name", v.Errors);
                    v.Text("name", name, 1, Limits.ColumnNameMax);
                    if (name is not null && name.Trim() != column.Name) { column.Name = name.Trim(); changed = true; }
                }
                if (Patch.Has(body, "category", out var c))
                {
                    var category = Patch.String(c, "category", v.Errors);
                    v.Check(category is not null && ColumnCategory.All.Contains(category), "category", "Categoria inválida.");
                    if (category is not null && ColumnCategory.All.Contains(category) && category != column.Category)
                    {
                        categoryChanged = (column.Category == ColumnCategory.Done) != (category == ColumnCategory.Done);
                        column.Category = category; changed = true;
                    }
                }
                if (Patch.Has(body, "wipLimit", out var w))
                {
                    int? wip = w.ValueKind == JsonValueKind.Number && w.TryGetInt32(out var x) ? x : null;
                    v.Check(w.ValueKind == JsonValueKind.Null || wip is >= Limits.WipMin and <= Limits.WipMax, "wipLimit", "Limite WIP entre 1 e 999.");
                    if (wip != column.WipLimit) { column.WipLimit = wip; changed = true; }
                }
                v.ThrowIfInvalid();
                if (changed)
                {
                    column.Version++;
                    if (categoryChanged)
                    {
                        // BR-COL-008: recompute completedAt in bulk; a single ColumnUpdated is emitted, clients recompute locally.
                        var isDone = column.Category == ColumnCategory.Done;
                        var now = ctx.Now;
                        await ctx.Db.Tasks.Where(t => t.ColumnId == column.Id && t.ArchivedAt == null)
                            .ExecuteUpdateAsync(s => s.SetProperty(t => t.CompletedAt, t => isDone ? now : null));
                    }
                    ctx.Emit(projectId, "ColumnUpdated", "Column", column.Id, column.Version, new { column = column.ToDto(), completedAtRecomputed = categoryChanged, completedAt = column.Category == ColumnCategory.Done ? ctx.Now : (DateTimeOffset?)null });
                }
                return new Mutation<ColumnDto>(column.ToDto(), ctx.CurrentSeq(projectId));
            }));

        api.MapPost("/columns/{columnId:guid}/move", async (Guid columnId, MoveColumnRequest req, CommandRunner runner) =>
            await runner.RunAsync("MoveColumn", async ctx =>
            {
                var (column, projectId) = await LoadColumnAsync(ctx, columnId);
                CheckVersion(req.ExpectedVersion, column.Version, column.ToDto(), required: true);
                var siblings = await ctx.Db.Columns.Where(c => c.BoardId == column.BoardId && c.ArchivedAt == null && c.Id != column.Id)
                    .OrderBy(c => c.Rank).ThenBy(c => c.Id).ToListAsync();
                var rank = PlaceBetween(siblings.Select(s => (s.Id, s.Rank)).ToList(), req.AfterColumnId, req.BeforeColumnId, "coluna");
                if (rank != column.Rank)
                {
                    column.Rank = rank;
                    column.Version++;
                    ctx.Emit(projectId, "ColumnReordered", "Column", column.Id, column.Version, new { column = column.ToDto() });
                }
                return new Mutation<ColumnDto>(column.ToDto(), ctx.CurrentSeq(projectId));
            }));

        api.MapPost("/columns/{columnId:guid}/archive", async (Guid columnId, CommandRunner runner) =>
            await runner.RunAsync("ArchiveColumn", async ctx =>
            {
                var (column, projectId) = await LoadColumnAsync(ctx, columnId);
                if (column.ArchivedAt is not null) return new Mutation<ColumnDto>(column.ToDto(), ctx.CurrentSeq(projectId));
                // Under the project lock, so no task can be moved in concurrently (AC-COL-006.2).
                var active = await ctx.Db.Tasks.CountAsync(t => t.ColumnId == column.Id && t.ArchivedAt == null);
                if (active > 0)
                    throw ApiProblem.Conflict("COLUMN_NOT_EMPTY", "Mova ou arquive as tarefas da coluna antes.", new Dictionary<string, object?> { ["activeTaskCount"] = active });
                if (await ctx.Db.Columns.CountAsync(c => c.BoardId == column.BoardId && c.ArchivedAt == null) <= 1)
                    throw ApiProblem.Conflict("LAST_COLUMN", "O quadro precisa de pelo menos uma coluna.");
                column.ArchivedAt = ctx.Now;
                column.Version++;
                ctx.Emit(projectId, "ColumnArchived", "Column", column.Id, column.Version, new { column = column.ToDto() });
                return new Mutation<ColumnDto>(column.ToDto(), ctx.CurrentSeq(projectId));
            }));

        api.MapPost("/columns/{columnId:guid}/restore", async (Guid columnId, CommandRunner runner) =>
            await runner.RunAsync("RestoreColumn", async ctx =>
            {
                var (column, projectId) = await LoadColumnAsync(ctx, columnId);
                if (column.ArchivedAt is null) return new Mutation<ColumnDto>(column.ToDto(), ctx.CurrentSeq(projectId));
                var last = await ctx.Db.Columns.Where(c => c.BoardId == column.BoardId && c.ArchivedAt == null).OrderByDescending(c => c.Rank).Select(c => c.Rank).FirstOrDefaultAsync();
                column.ArchivedAt = null;
                column.Rank = Rank.Between(last, null);
                column.Version++;
                ctx.Emit(projectId, "ColumnRestored", "Column", column.Id, column.Version, new { column = column.ToDto() });
                return new Mutation<ColumnDto>(column.ToDto(), ctx.CurrentSeq(projectId));
            }));
    }

    /// <summary>
    /// Computes a rank between the requested neighbours. Falls back to the after-anchor, then the before-anchor, then the
    /// end — neighbour changes never cause conflicts (BR-TASK-023, SPEC-BOARD §7.2).
    /// </summary>
    public static string PlaceBetween(IReadOnlyList<(Guid Id, string Rank)> ordered, Guid? afterId, Guid? beforeId, string what)
    {
        var afterIdx = afterId is { } a ? IndexOf(ordered, a) : -1;
        var beforeIdx = beforeId is { } b ? IndexOf(ordered, b) : -1;
        if (afterId is not null && afterIdx < 0 && beforeId is not null && beforeIdx < 0 && ordered.Count > 0)
        {
            // Both anchors gone: append.
            return Rank.Between(ordered[^1].Rank, null);
        }
        if (afterIdx >= 0 && (beforeIdx < 0 || beforeIdx != afterIdx + 1))
        {
            var next = afterIdx + 1 < ordered.Count ? ordered[afterIdx + 1].Rank : null;
            return Rank.Between(ordered[afterIdx].Rank, next);
        }
        if (afterIdx >= 0) return Rank.Between(ordered[afterIdx].Rank, ordered[beforeIdx].Rank);
        if (beforeIdx >= 0)
        {
            var prev = beforeIdx > 0 ? ordered[beforeIdx - 1].Rank : null;
            return Rank.Between(prev, ordered[beforeIdx].Rank);
        }
        if (afterId is null && beforeId is null && ordered.Count > 0 && what == "top") return Rank.Between(null, ordered[0].Rank);
        return Rank.Between(ordered.Count > 0 ? ordered[^1].Rank : null, null);
    }

    private static int IndexOf(IReadOnlyList<(Guid Id, string Rank)> list, Guid id)
    {
        for (var i = 0; i < list.Count; i++) if (list[i].Id == id) return i;
        return -1;
    }

    public static void CheckVersion<T>(long? expected, long actual, T current, bool required = false)
    {
        if (expected is null)
        {
            if (required) throw ApiProblem.Validation(new Dictionary<string, string[]> { ["expectedVersion"] = ["Campo obrigatório."] });
            return;
        }
        if (expected != actual)
            throw ApiProblem.Conflict("VERSION_CONFLICT", "O recurso foi alterado por outra pessoa.", new Dictionary<string, object?> { ["current"] = current });
    }

    private static async Task<(Board Board, Guid ProjectId)> LoadBoardAsync(CommandContext ctx, Guid boardId)
    {
        var projectId = await ctx.Access.ProjectOfBoardAsync(boardId) ?? throw ApiProblem.NotFound("Quadro");
        await ctx.AuthorizeAsync(projectId, ProjectRole.ProjectAdmin);
        return (await ctx.Db.Boards.SingleAsync(b => b.Id == boardId), projectId);
    }

    private static async Task<(BoardColumn Column, Guid ProjectId)> LoadColumnAsync(CommandContext ctx, Guid columnId)
    {
        var projectId = await ctx.Access.ProjectOfColumnAsync(columnId) ?? throw ApiProblem.NotFound("Coluna");
        await ctx.AuthorizeAsync(projectId, ProjectRole.ProjectAdmin);
        return (await ctx.Db.Columns.SingleAsync(c => c.Id == columnId), projectId);
    }

    private static Task<IResult> SetBoardArchived(CommandRunner runner, Guid boardId, bool archive) =>
        runner.RunAsync(archive ? "ArchiveBoard" : "RestoreBoard", async ctx =>
        {
            var (board, projectId) = await LoadBoardAsync(ctx, boardId);
            if ((board.ArchivedAt is not null) == archive) return new Mutation<BoardDto>(board.ToDto(), ctx.CurrentSeq(projectId));
            if (archive && await ctx.Db.Boards.CountAsync(b => b.ProjectId == projectId && b.ArchivedAt == null) <= 1)
                throw ApiProblem.Conflict("LAST_BOARD", "O projeto precisa de pelo menos um quadro ativo.");
            board.ArchivedAt = archive ? ctx.Now : null;
            board.Version++;
            ctx.Emit(projectId, archive ? "BoardArchived" : "BoardRestored", "Board", board.Id, board.Version, new { board = board.ToDto() });
            return new Mutation<BoardDto>(board.ToDto(), ctx.CurrentSeq(projectId));
        });
}
