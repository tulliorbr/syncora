using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Modules.Projects;
using Syncora.Domain;

namespace Syncora.Api.Modules.Organizations;

public sealed record CreateOrgRequest(string? Name);
public sealed record OrgDto(Guid Id, string Name, string Slug, OrgRole MyRole);
public sealed record OrgMemberDto(Guid UserId, string DisplayName, string Email, string AvatarColor, OrgRole Role, DateTimeOffset JoinedAt);
public sealed record ChangeOrgRoleRequest(OrgRole Role);

public static partial class OrganizationEndpoints
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonSlug();

    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/orgs", async (CreateOrgRequest req, CommandRunner runner) =>
            await runner.RunAsync("CreateOrg", async ctx =>
            {
                new Validator().Text("name", req.Name, Limits.OrgNameMin, Limits.OrgNameMax).ThrowIfInvalid();
                if (await ctx.Db.OrgMembers.CountAsync(m => m.UserId == ctx.UserId) >= Limits.OrgsPerUser)
                    throw ApiProblem.Conflict("LIMIT_REACHED", "Limite de organizações atingido.");
                var name = req.Name!.Trim();
                var baseSlug = NonSlug().Replace(Text.RemoveDiacritics(name).ToLowerInvariant(), "-").Trim('-');
                if (baseSlug.Length == 0) baseSlug = "org";
                var slug = baseSlug;
                for (var i = 2; await ctx.Db.Organizations.AnyAsync(o => o.Slug == slug); i++) slug = $"{baseSlug}-{i}";
                var org = new Organization { Id = Guid.CreateVersion7(), Name = name, Slug = slug, CreatedAt = ctx.Now };
                ctx.Db.Organizations.Add(org);
                ctx.Db.OrgMembers.Add(new OrgMember { OrgId = org.Id, UserId = ctx.UserId, Role = OrgRole.Owner, JoinedAt = ctx.Now });
                var user = await ctx.Db.Users.SingleAsync(u => u.Id == ctx.UserId);
                user.LastOrgId = org.Id;
                await ctx.Db.SaveChangesAsync();
                return new OrgDto(org.Id, org.Name, org.Slug, OrgRole.Owner);
            }, StatusCodes.Status201Created));

        api.MapPatch("/orgs/{orgId:guid}", async (Guid orgId, CreateOrgRequest req, CommandRunner runner) =>
            await runner.RunAsync("RenameOrg", async ctx =>
            {
                var role = await ctx.Access.RequireOrgAsync(ctx.UserId, orgId, OrgRole.Admin);
                new Validator().Text("name", req.Name, Limits.OrgNameMin, Limits.OrgNameMax).ThrowIfInvalid();
                var org = await ctx.Db.Organizations.SingleAsync(o => o.Id == orgId);
                org.Name = req.Name!.Trim();
                await ctx.Db.SaveChangesAsync();
                return new OrgDto(org.Id, org.Name, org.Slug, role);
            }));

        api.MapGet("/orgs/{orgId:guid}/members", async (Guid orgId, string? cursor, int? limit, CurrentUser user, AppDbContext db, ProjectAccess access) =>
        {
            await access.RequireOrgAsync(user.Id, orgId, OrgRole.Member);
            var take = Cursor.Limit(limit);
            var query = db.OrgMembers.AsNoTracking().Where(m => m.OrgId == orgId);
            if (Cursor.Decode(cursor) is var (at, id))
                query = query.Where(m => m.JoinedAt > at || (m.JoinedAt == at && m.UserId.CompareTo(id) > 0));
            var rows = await query.OrderBy(m => m.JoinedAt).ThenBy(m => m.UserId).Take(take + 1)
                .Select(m => new OrgMemberDto(m.UserId, m.User.DisplayName, m.User.Email!, m.User.AvatarColor, m.Role, m.JoinedAt)).ToListAsync();
            var items = rows.Take(take).ToList();
            return Results.Json(new Page<OrgMemberDto>(items, rows.Count > take ? Cursor.Encode(items[^1].JoinedAt, items[^1].UserId) : null), Json.Options);
        });

        api.MapPatch("/orgs/{orgId:guid}/members/{userId:guid}", async (Guid orgId, Guid userId, ChangeOrgRoleRequest req, CommandRunner runner) =>
            await runner.RunAsync("ChangeOrgRole", async ctx =>
            {
                var actorRole = await ctx.Access.RequireOrgAsync(ctx.UserId, orgId, OrgRole.Admin);
                var member = await ctx.Db.OrgMembers.SingleOrDefaultAsync(m => m.OrgId == orgId && m.UserId == userId) ?? throw ApiProblem.NotFound("Membro");
                if (!EffectiveRole.CanManageMember(actorRole, member.Role) || !EffectiveRole.CanAssignOrgRole(actorRole, req.Role))
                    throw ApiProblem.Forbidden();
                if (member.Role == OrgRole.Owner && req.Role != OrgRole.Owner && await IsLastOwnerAsync(ctx.Db, orgId))
                    throw ApiProblem.Conflict("LAST_OWNER", "A organização precisa de pelo menos um Owner.");
                member.Role = req.Role;
                await ctx.Db.SaveChangesAsync();
                return new { userId, role = member.Role };
            }));

        api.MapDelete("/orgs/{orgId:guid}/members/{userId:guid}", async (Guid orgId, Guid userId, CommandRunner runner) =>
            await runner.RunAsync("RemoveOrgMember", ctx => RemoveFromOrgAsync(ctx, orgId, userId)));

        api.MapPost("/orgs/{orgId:guid}/leave", async (Guid orgId, CommandRunner runner, CurrentUser user) =>
            await runner.RunAsync("LeaveOrg", ctx => RemoveFromOrgAsync(ctx, orgId, user.Id)));
    }

    private static Task<bool> IsLastOwnerAsync(AppDbContext db, Guid orgId) =>
        db.OrgMembers.Where(m => m.OrgId == orgId && m.Role == OrgRole.Owner).CountAsync().ContinueWith(t => t.Result <= 1, TaskScheduler.Default);

    /// <summary>FR-ORG-005/011/012: removes the org membership and revokes access to every project of the org.</summary>
    private static async Task<object> RemoveFromOrgAsync(CommandContext ctx, Guid orgId, Guid userId)
    {
        var self = userId == ctx.UserId;
        var actorRole = await ctx.Access.RequireOrgAsync(ctx.UserId, orgId, self ? OrgRole.Member : OrgRole.Admin);
        var member = await ctx.Db.OrgMembers.SingleOrDefaultAsync(m => m.OrgId == orgId && m.UserId == userId) ?? throw ApiProblem.NotFound("Membro");
        if (!self && !EffectiveRole.CanManageMember(actorRole, member.Role)) throw ApiProblem.Forbidden();
        if (member.Role == OrgRole.Owner && await IsLastOwnerAsync(ctx.Db, orgId))
            throw ApiProblem.Conflict("LAST_OWNER", "A organização precisa de pelo menos um Owner.");

        // Projects the user could access: all of the org for Owner/Admin, explicit memberships otherwise. Lock in id order.
        var projectIds = member.Role is OrgRole.Owner or OrgRole.Admin
            ? await ctx.Db.Projects.Where(p => p.OrgId == orgId).Select(p => p.Id).ToListAsync()
            : await ctx.Db.ProjectMembers.Where(pm => pm.UserId == userId && ctx.Db.Projects.Any(p => p.Id == pm.ProjectId && p.OrgId == orgId))
                .Select(pm => pm.ProjectId).ToListAsync();
        projectIds.Sort();
        foreach (var pid in projectIds) await ctx.LockProjectAsync(pid);

        ctx.Db.OrgMembers.Remove(member);
        await ctx.Db.SaveChangesAsync();
        foreach (var pid in projectIds) await Membership.RevokeAsync(ctx, pid, userId);
        return new { removed = userId };
    }
}

