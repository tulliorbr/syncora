using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Shared;
using Syncora.Domain;

namespace Syncora.Api.Modules.Tasks;

public sealed record LabelRequest(string? Name, string? Color);

/// <summary>FR-TASK-008 / BR-TASK-006.</summary>
public static class LabelEndpoints
{
    public static readonly string[] Palette =
        ["#ef4444", "#f97316", "#eab308", "#22c55e", "#14b8a6", "#06b6d4", "#3b82f6", "#6366f1", "#a855f7", "#ec4899", "#64748b", "#78716c"];

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/projects/{projectId:guid}/labels", async (Guid projectId, bool? includeArchived, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
            var labels = await db.Labels.AsNoTracking().Where(l => l.ProjectId == projectId && (includeArchived == true || l.ArchivedAt == null))
                .OrderBy(l => l.Name).ToListAsync();
            return Results.Json(labels.Select(l => l.ToDto()), Json.Options);
        });

        api.MapPost("/projects/{projectId:guid}/labels", async (Guid projectId, LabelRequest req, CommandRunner runner) =>
            await runner.RunAsync("CreateLabel", async ctx =>
            {
                await ctx.AuthorizeAsync(projectId, ProjectRole.Editor);
                Validate(req, requireAll: true);
                var name = req.Name!.Trim();
                if (await ctx.Db.Labels.CountAsync(l => l.ProjectId == projectId && l.ArchivedAt == null) >= Limits.LabelsPerProject)
                    throw ApiProblem.Conflict("LIMIT_REACHED", "Limite de etiquetas atingido.");
                await EnsureNameFree(ctx.Db, projectId, name, null);
                var label = new Label { Id = Guid.CreateVersion7(), ProjectId = projectId, Name = name, Color = req.Color! };
                ctx.Db.Labels.Add(label);
                ctx.Emit(projectId, "LabelCreated", "Label", label.Id, null, new { label = label.ToDto() });
                return new Mutation<LabelDto>(label.ToDto(), ctx.CurrentSeq(projectId));
            }, StatusCodes.Status201Created));

        api.MapPatch("/labels/{labelId:guid}", async (Guid labelId, LabelRequest req, CommandRunner runner) =>
            await runner.RunAsync("UpdateLabel", async ctx =>
            {
                var (label, projectId) = await LoadAsync(ctx, labelId);
                Validate(req, requireAll: false);
                if (req.Name is not null)
                {
                    await EnsureNameFree(ctx.Db, projectId, req.Name.Trim(), label.Id);
                    label.Name = req.Name.Trim();
                }
                if (req.Color is not null) label.Color = req.Color;
                ctx.Emit(projectId, "LabelUpdated", "Label", label.Id, null, new { label = label.ToDto() });
                return new Mutation<LabelDto>(label.ToDto(), ctx.CurrentSeq(projectId));
            }));

        api.MapPost("/labels/{labelId:guid}/archive", (Guid labelId, CommandRunner runner) => SetArchived(runner, labelId, true));
        api.MapPost("/labels/{labelId:guid}/restore", (Guid labelId, CommandRunner runner) => SetArchived(runner, labelId, false));
    }

    private static void Validate(LabelRequest req, bool requireAll) =>
        new Validator()
            .Text("name", req.Name, 1, Limits.LabelNameMax, required: requireAll)
            .Check(req.Color is null ? !requireAll : Palette.Contains(req.Color), "color", "Cor fora da paleta.")
            .ThrowIfInvalid();

    private static async Task EnsureNameFree(AppDbContext db, Guid projectId, string name, Guid? exceptId)
    {
        var lower = name.ToLowerInvariant();
        if (await db.Labels.AnyAsync(l => l.ProjectId == projectId && l.ArchivedAt == null && l.Name.ToLower() == lower && l.Id != exceptId))
            throw ApiProblem.Conflict("LABEL_NAME_TAKEN", "Já existe uma etiqueta com este nome.");
    }

    private static async Task<(Label Label, Guid ProjectId)> LoadAsync(CommandContext ctx, Guid labelId)
    {
        var projectId = await ctx.Access.ProjectOfLabelAsync(labelId) ?? throw ApiProblem.NotFound("Etiqueta");
        await ctx.AuthorizeAsync(projectId, ProjectRole.Editor);
        return (await ctx.Db.Labels.SingleAsync(l => l.Id == labelId), projectId);
    }

    private static Task<IResult> SetArchived(CommandRunner runner, Guid labelId, bool archive) =>
        runner.RunAsync(archive ? "ArchiveLabel" : "RestoreLabel", async ctx =>
        {
            var (label, projectId) = await LoadAsync(ctx, labelId);
            if ((label.ArchivedAt is not null) != archive)
            {
                if (!archive) await EnsureNameFree(ctx.Db, projectId, label.Name, label.Id);
                label.ArchivedAt = archive ? ctx.Now : null;
                ctx.Emit(projectId, archive ? "LabelArchived" : "LabelUpdated", "Label", label.Id, null, new { label = label.ToDto() });
            }
            return new Mutation<LabelDto>(label.ToDto(), ctx.CurrentSeq(projectId));
        });
}
