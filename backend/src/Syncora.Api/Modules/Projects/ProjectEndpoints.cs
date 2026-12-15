using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Outbox;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Shared;
using Syncora.Domain;

namespace Syncora.Api.Modules.Projects;

public sealed record CreateProjectRequest(string? Name, string? Key, string? Description);
public sealed record AddMemberRequest(Guid UserId, ProjectRole Role);
public sealed record ChangeRoleRequest(ProjectRole Role);
public sealed record ProjectListItem(ProjectDto Project, ProjectRole Role, int OpenTasks, int MyOpenTasks);
public sealed record ProjectDetails(ProjectDto Project, ProjectRole MyRole, IReadOnlyList<BoardDto> Boards, long Seq);
public sealed record EventsPage(IReadOnlyList<EventEnvelope> Events, long CurrentSeq, bool HasMore);
public sealed record ActivityDto(Guid Id, Guid? TaskId, Guid EventId, Guid? ActorId, string ActorName, string Kind, JsonElement Data, DateTimeOffset OccurredAt);

public static class ProjectEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/orgs/{orgId:guid}/projects", async (Guid orgId, string? archived, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            var orgRole = await access.RequireOrgAsync(user.Id, orgId, OrgRole.Member);
            var includeArchived = archived is "true" or "include";
            var onlyArchived = archived is "only";
            var uid = user.Id;
            var query = db.Projects.AsNoTracking().Where(p => p.OrgId == orgId);
            if (orgRole == OrgRole.Member) query = query.Where(p => db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == uid));
            if (onlyArchived) query = query.Where(p => p.ArchivedAt != null);
            else if (!includeArchived) query = query.Where(p => p.ArchivedAt == null);
            var rows = await query.OrderBy(p => p.Name).Select(p => new
            {
                Project = p,
                ProjectRole = db.ProjectMembers.Where(m => m.ProjectId == p.Id && m.UserId == uid).Select(m => (ProjectRole?)m.Role).FirstOrDefault(),
                Open = db.Tasks.Count(t => t.ProjectId == p.Id && t.ArchivedAt == null && t.CompletedAt == null),
                Mine = db.Tasks.Count(t => t.ProjectId == p.Id && t.ArchivedAt == null && t.CompletedAt == null && t.Assignees.Any(a => a.UserId == uid)),
            }).ToListAsync();
            return Results.Json(rows.Select(r => new ProjectListItem(r.Project.ToDto(), EffectiveRole.Resolve(orgRole, r.ProjectRole) ?? ProjectRole.Viewer, r.Open, r.Mine)), Json.Options);
        });

        api.MapPost("/orgs/{orgId:guid}/projects", async (Guid orgId, CreateProjectRequest req, CommandRunner runner) =>
            await runner.RunAsync("CreateProject", async ctx =>
            {
                await ctx.Access.RequireOrgAsync(ctx.UserId, orgId, OrgRole.Member);
                var name = req.Name?.Trim();
                var key = string.IsNullOrWhiteSpace(req.Key) ? ProjectKey.Suggest(name ?? "") : req.Key.Trim().ToUpperInvariant();
                new Validator()
                    .Text("name", req.Name, 1, Limits.ProjectNameMax)
                    .Text("description", req.Description, 0, Limits.ProjectDescriptionMax, required: false, singleLine: false)
                    .Check(ProjectKey.IsValid(key), "key", "Chave deve ter 2–10 caracteres A–Z/0–9 e começar com letra.")
                    .ThrowIfInvalid();
                if (await ctx.Db.Projects.AnyAsync(p => p.OrgId == orgId && p.Key == key))
                    throw ApiProblem.Conflict("PROJECT_KEY_TAKEN", "Esta chave já é usada por outro projeto da organização.");

                var project = new Project
                {
                    Id = Guid.CreateVersion7(), OrgId = orgId, Name = name!, Key = key, Description = req.Description?.Trim(), CreatedAt = ctx.Now,
                };
                ctx.Db.Projects.Add(project);
                ctx.Db.ProjectMembers.Add(new ProjectMember { ProjectId = project.Id, UserId = ctx.UserId, Role = ProjectRole.ProjectAdmin, JoinedAt = ctx.Now });
                CreateDefaultBoard(ctx.Db, project.Id, "Quadro principal", ctx.Now);
                try { await ctx.Db.SaveChangesAsync(); }
                catch (DbUpdateException ex) when (CommandRunner.IsUniqueViolation(ex))
                {
                    throw ApiProblem.Conflict("PROJECT_KEY_TAKEN", "Esta chave já é usada por outro projeto da organização.");
                }
                return project.ToDto();
            }, StatusCodes.Status201Created));

        api.MapGet("/projects/{projectId:guid}", async (Guid projectId, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            var role = await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId);
            var boards = await db.Boards.AsNoTracking().Where(b => b.ProjectId == projectId).OrderBy(b => b.CreatedAt).ToListAsync();
            return Results.Json(new ProjectDetails(project.ToDto(), role, boards.Select(b => b.ToDto()).ToList(), project.EventSeq), Json.Options);
        });

        api.MapPatch("/projects/{projectId:guid}", async (Guid projectId, JsonElement body, CommandRunner runner) =>
            await runner.RunAsync("UpdateProject", async ctx =>
            {
                var (project, _) = await ctx.AuthorizeAsync(projectId, ProjectRole.ProjectAdmin);
                var v = new Validator();
                if (Patch.Long(body, "expectedVersion") is { } expected && expected != project.Version)
                    throw ApiProblem.Conflict("VERSION_CONFLICT", "O projeto foi alterado por outra pessoa.", new Dictionary<string, object?> { ["current"] = project.ToDto() });
                var changed = false;
                if (Patch.Has(body, "name", out var n))
                {
                    var name = Patch.String(n, "name", v.Errors);
                    v.Text("name", name, 1, Limits.ProjectNameMax);
                    if (name is not null && name.Trim() != project.Name) { project.Name = name.Trim(); changed = true; }
                }
                if (Patch.Has(body, "description", out var d))
                {
                    var desc = Patch.String(d, "description", v.Errors);
                    v.Text("description", desc, 0, Limits.ProjectDescriptionMax, required: false, singleLine: false);
                    if (desc?.Trim() != project.Description) { project.Description = desc?.Trim(); changed = true; }
                }
                if (Patch.Has(body, "key", out var k))
                {
                    var key = Patch.String(k, "key", v.Errors)?.Trim().ToUpperInvariant();
                    v.Check(ProjectKey.IsValid(key), "key", "Chave inválida.");
                    if (key is not null && key != project.Key)
                    {
                        if (project.TaskSeq > 0) throw ApiProblem.Conflict("PROJECT_KEY_LOCKED", "A chave não pode mudar depois que tarefas foram criadas.");
                        if (await ctx.Db.Projects.AnyAsync(p => p.OrgId == project.OrgId && p.Key == key && p.Id != project.Id))
                            throw ApiProblem.Conflict("PROJECT_KEY_TAKEN", "Esta chave já é usada por outro projeto da organização.");
                        project.Key = key; changed = true;
                    }
                }
                v.ThrowIfInvalid();
                if (changed)
                {
                    project.Version++;
                    ctx.Emit(projectId, "ProjectUpdated", "Project", projectId, project.Version, new { project = project.ToDto() });
                }
                return new Mutation<ProjectDto>(project.ToDto(), ctx.CurrentSeq(projectId));
            }));

        api.MapPost("/projects/{projectId:guid}/archive", (Guid projectId, CommandRunner runner) => SetArchived(runner, projectId, true));
        api.MapPost("/projects/{projectId:guid}/restore", (Guid projectId, CommandRunner runner) => SetArchived(runner, projectId, false));

        // ----- members -----
        api.MapGet("/projects/{projectId:guid}/members", async (Guid projectId, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            return Results.Json(await Queries.ProjectMembersAsync(db, projectId), Json.Options);
        });

        api.MapPost("/projects/{projectId:guid}/members", async (Guid projectId, AddMemberRequest req, CommandRunner runner) =>
            await runner.RunAsync("AddProjectMember", async ctx =>
            {
                var (project, _) = await ctx.AuthorizeAsync(projectId, ProjectRole.ProjectAdmin);
                if (!await ctx.Db.OrgMembers.AnyAsync(m => m.OrgId == project.OrgId && m.UserId == req.UserId))
                    throw ApiProblem.Unprocessable("NOT_ORG_MEMBER", "O usuário não pertence à organização. Use um convite.");
                await Membership.GrantAsync(ctx, projectId, req.UserId, req.Role, notify: true);
                return new Mutation<MemberDto?>(await Queries.MemberAsync(ctx.Db, projectId, req.UserId), ctx.CurrentSeq(projectId));
            }, StatusCodes.Status201Created));

        api.MapPatch("/projects/{projectId:guid}/members/{userId:guid}", async (Guid projectId, Guid userId, ChangeRoleRequest req, CommandRunner runner) =>
            await runner.RunAsync("ChangeProjectRole", async ctx =>
            {
                await ctx.AuthorizeAsync(projectId, ProjectRole.ProjectAdmin);
                if (!await ctx.Db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId))
                    throw ApiProblem.NotFound("Membro");
                await Membership.GrantAsync(ctx, projectId, userId, req.Role, notify: false);
                return new Mutation<MemberDto?>(await Queries.MemberAsync(ctx.Db, projectId, userId), ctx.CurrentSeq(projectId));
            }));

        api.MapDelete("/projects/{projectId:guid}/members/{userId:guid}", async (Guid projectId, Guid userId, CommandRunner runner) =>
            await runner.RunAsync("RemoveProjectMember", async ctx =>
            {
                var self = userId == ctx.UserId;
                await ctx.AuthorizeAsync(projectId, self ? ProjectRole.Viewer : ProjectRole.ProjectAdmin, allowArchived: true);
                if (!await ctx.Db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId))
                    throw ApiProblem.NotFound("Membro");
                await Membership.RevokeAsync(ctx, projectId, userId);
                return new Mutation<object?>(null, ctx.CurrentSeq(projectId));
            }));

        // ----- recovery & activity -----
        api.MapGet("/projects/{projectId:guid}/events", async (Guid projectId, long afterSeq, int? limit, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            var take = Math.Clamp(limit ?? 500, 1, 500);
            var currentSeq = await db.Projects.Where(p => p.Id == projectId).Select(p => p.EventSeq).SingleAsync();
            if (afterSeq < currentSeq)
            {
                var minSeq = await db.ProjectEvents.Where(e => e.ProjectId == projectId).MinAsync(e => (long?)e.Seq) ?? currentSeq + 1;
                if (afterSeq < minSeq - 1) throw ApiProblem.Gone("EVENTS_EXPIRED", "Eventos fora da janela de retenção; recarregue o quadro.");
            }
            var events = await db.ProjectEvents.AsNoTracking()
                .Where(e => e.ProjectId == projectId && e.Seq > afterSeq)
                .OrderBy(e => e.Seq).Take(take + 1).ToListAsync();
            var hasMore = events.Count > take;
            return Results.Json(new EventsPage(events.Take(take).Select(EventEnvelope.From).ToList(), currentSeq, hasMore), Json.Options);
        });

        api.MapGet("/projects/{projectId:guid}/activity", async (Guid projectId, string? cursor, int? limit, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            return Results.Json(await ActivityPageAsync(db.ActivityEntries.Where(a => a.ProjectId == projectId), cursor, limit), Json.Options);
        });
    }

    public static async Task<Page<ActivityDto>> ActivityPageAsync(IQueryable<ActivityEntry> query, string? cursor, int? limit)
    {
        var take = Cursor.Limit(limit, 30);
        if (Cursor.Decode(cursor) is var (at, id))
            query = query.Where(a => a.OccurredAt < at || (a.OccurredAt == at && a.Id.CompareTo(id) < 0));
        var rows = await query.AsNoTracking().OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id).Take(take + 1).ToListAsync();
        var items = rows.Take(take).Select(a => new ActivityDto(a.Id, a.TaskId, a.EventId, a.ActorId, a.ActorName, a.Kind,
            JsonDocument.Parse(a.Data).RootElement.Clone(), a.OccurredAt)).ToList();
        return new Page<ActivityDto>(items, rows.Count > take ? Cursor.Encode(items[^1].OccurredAt, items[^1].Id) : null);
    }

    public static Board CreateDefaultBoard(AppDbContext db, Guid projectId, string name, DateTimeOffset now)
    {
        var board = new Board { Id = Guid.CreateVersion7(), ProjectId = projectId, Name = name, CreatedAt = now };
        db.Boards.Add(board);
        var ranks = Rank.Spread(3);
        (string Name, string Category)[] defaults = [("A fazer", ColumnCategory.Todo), ("Em andamento", ColumnCategory.InProgress), ("Concluído", ColumnCategory.Done)];
        for (var i = 0; i < defaults.Length; i++)
            db.Columns.Add(new BoardColumn { Id = Guid.CreateVersion7(), BoardId = board.Id, ProjectId = projectId, Name = defaults[i].Name, Category = defaults[i].Category, Rank = ranks[i] });
        return board;
    }

    private static Task<IResult> SetArchived(CommandRunner runner, Guid projectId, bool archive) =>
        runner.RunAsync(archive ? "ArchiveProject" : "RestoreProject", async ctx =>
        {
            var (project, _) = await ctx.AuthorizeAsync(projectId, ProjectRole.ProjectAdmin, allowArchived: true);
            if ((project.ArchivedAt is not null) != archive)
            {
                project.ArchivedAt = archive ? ctx.Now : null;
                project.Version++;
                ctx.Emit(projectId, archive ? "ProjectArchived" : "ProjectRestored", "Project", projectId, project.Version, new { project = project.ToDto() });
            }
            return new Mutation<ProjectDto>(project.ToDto(), ctx.CurrentSeq(projectId));
        });
}
