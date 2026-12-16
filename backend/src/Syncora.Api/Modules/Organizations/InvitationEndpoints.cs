using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Modules.Projects;
using Syncora.Domain;

namespace Syncora.Api.Modules.Organizations;

public sealed record InviteRequest(string? Email, OrgRole OrgRole = OrgRole.Member, List<ProjectGrant>? Projects = null);
public sealed record InvitationDto(Guid Id, string Email, OrgRole OrgRole, IReadOnlyList<ProjectGrant> Projects, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
public sealed record InviteResult(InvitationDto? Invitation, string? Link, bool AddedDirectly);
public sealed record InvitationPreview(string OrgName, string InvitedBy, string EmailMasked);
public sealed record AcceptResult(Guid OrgId, IReadOnlyList<Guid> ProjectIds, IReadOnlyList<Guid> SkippedArchivedProjects);

public static class InvitationEndpoints
{
    private static readonly TimeSpan Validity = TimeSpan.FromDays(7);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/orgs/{orgId:guid}/invitations", async (Guid orgId, InviteRequest req, CommandRunner runner, HttpContext http, ILoggerFactory logs) =>
            await runner.RunAsync("Invite", async ctx =>
            {
                var email = req.Email?.Trim().ToLowerInvariant();
                new Validator().Text("email", email, 3, 256).Check(email is null || email.Contains('@'), "email", "E-mail inválido.").ThrowIfInvalid();
                var grants = (req.Projects ?? []).DistinctBy(g => g.ProjectId).ToList();
                var actorOrgRole = await ctx.Access.RequireOrgAsync(ctx.UserId, orgId, OrgRole.Member);

                // Permission: org Admin+, or ProjectAdmin of every project in the invite with org role Member (FR-PROJ-008).
                if (actorOrgRole < OrgRole.Admin)
                {
                    if (req.OrgRole != OrgRole.Member || grants.Count == 0) throw ApiProblem.Forbidden();
                    foreach (var g in grants) await ctx.Access.RequireAsync(ctx.UserId, g.ProjectId, ProjectRole.ProjectAdmin);
                }
                if (!EffectiveRole.CanAssignOrgRole(actorOrgRole, req.OrgRole)) throw ApiProblem.Forbidden();
                var grantIds = grants.Select(g => g.ProjectId).ToList();
                if (await ctx.Db.Projects.CountAsync(p => grantIds.Contains(p.Id) && p.OrgId == orgId) != grantIds.Count)
                    throw ApiProblem.Unprocessable("INVALID_PROJECT", "Projeto inválido para esta organização.");

                var existingUser = await ctx.Db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == email!.ToUpperInvariant());
                if (existingUser is not null && await ctx.Db.OrgMembers.AnyAsync(m => m.OrgId == orgId && m.UserId == existingUser.Id))
                {
                    // BR-ORG-005: already an org member → add directly to the projects.
                    if (grants.Count == 0) throw ApiProblem.Conflict("ALREADY_MEMBER", "Esta pessoa já é membro da organização.");
                    foreach (var g in grants.OrderBy(g => g.ProjectId))
                    {
                        await ctx.AuthorizeAsync(g.ProjectId, actorOrgRole >= OrgRole.Admin ? ProjectRole.Viewer : ProjectRole.ProjectAdmin);
                        await Membership.GrantAsync(ctx, g.ProjectId, existingUser.Id, g.Role, notify: true);
                    }
                    return new InviteResult(null, null, AddedDirectly: true);
                }

                var pending = await ctx.Db.Invitations.Where(i => i.OrgId == orgId && i.Email == email && i.AcceptedAt == null && i.RevokedAt == null).ToListAsync();
                foreach (var p in pending) p.RevokedAt = ctx.Now; // BR-ORG-003: new invite replaces the previous one
                await ctx.Db.SaveChangesAsync();

                var (token, hash) = NewToken();
                var inv = new Invitation
                {
                    Id = Guid.CreateVersion7(), OrgId = orgId, Email = email!, OrgRole = req.OrgRole, ProjectGrants = grants,
                    TokenHash = hash, InvitedBy = ctx.UserId, CreatedAt = ctx.Now, ExpiresAt = ctx.Now + Validity,
                };
                ctx.Db.Invitations.Add(inv);
                var link = $"{http.Request.Scheme}://{http.Request.Host}/invite/{token}";
                // The link is a bearer secret: it goes back to the inviter in the response, never to logs outside
                // Development (dev mailbox, P5). No e-mail in logs either (NFR-PRIV-003).
                var mailbox = logs.CreateLogger("Syncora.Mailbox");
                if (http.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
                    mailbox.LogInformation("Invitation {InvitationId} created. Link: {Link}", inv.Id, link);
                else
                    mailbox.LogInformation("Invitation {InvitationId} created.", inv.Id);
                return new InviteResult(ToDto(inv), link, AddedDirectly: false);
            }, StatusCodes.Status201Created));

        api.MapGet("/orgs/{orgId:guid}/invitations", async (Guid orgId, CurrentUser user, AppDbContext db, ProjectAccess access, TimeProvider clock) =>
        {
            await access.RequireOrgAsync(user.Id, orgId, OrgRole.Admin);
            var now = clock.GetUtcNow();
            var items = await db.Invitations.AsNoTracking()
                .Where(i => i.OrgId == orgId && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
                .OrderByDescending(i => i.CreatedAt).ToListAsync();
            return Results.Json(items.Select(ToDto), Json.Options);
        });

        api.MapPost("/orgs/{orgId:guid}/invitations/{id:guid}/resend", async (Guid orgId, Guid id, CommandRunner runner, HttpContext http) =>
            await runner.RunAsync("ResendInvitation", async ctx =>
            {
                var inv = await LoadManageable(ctx, orgId, id);
                var (token, hash) = NewToken();
                inv.TokenHash = hash;
                inv.ExpiresAt = ctx.Now + Validity;
                return new InviteResult(ToDto(inv), $"{http.Request.Scheme}://{http.Request.Host}/invite/{token}", false);
            }));

        api.MapDelete("/orgs/{orgId:guid}/invitations/{id:guid}", async (Guid orgId, Guid id, CommandRunner runner) =>
            await runner.RunAsync("RevokeInvitation", async ctx =>
            {
                var inv = await LoadManageable(ctx, orgId, id);
                inv.RevokedAt = ctx.Now;
                return new { revoked = id };
            }));

        api.MapGet("/invitations/{token}", async (string token, AppDbContext db, TimeProvider clock) =>
        {
            var inv = await FindValidAsync(db, token, clock.GetUtcNow());
            var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == inv.OrgId);
            var inviter = await db.Users.AsNoTracking().Where(u => u.Id == inv.InvitedBy).Select(u => u.DisplayName).SingleOrDefaultAsync() ?? "";
            return Results.Json(new InvitationPreview(org.Name, inviter, Mask(inv.Email)), Json.Options);
        }).AllowAnonymous();

        api.MapPost("/invitations/{token}/accept", async (string token, CommandRunner runner) =>
            await runner.RunAsync("AcceptInvitation", async ctx =>
            {
                var hash = Hash(token);
                var inv = await ctx.Db.Invitations.FromSqlInterpolated($"SELECT * FROM invitations WHERE token_hash = {hash} FOR UPDATE").SingleOrDefaultAsync()
                          ?? throw ApiProblem.Gone("INVITATION_INVALID", "Convite inválido ou expirado.");
                var me = await ctx.Db.Users.SingleAsync(u => u.Id == ctx.UserId);
                if (!string.Equals(me.Email, inv.Email, StringComparison.OrdinalIgnoreCase))
                    throw new ApiProblem(403, "INVITATION_EMAIL_MISMATCH", "Este convite é para outro e-mail.");
                var alreadyMember = await ctx.Db.OrgMembers.AnyAsync(m => m.OrgId == inv.OrgId && m.UserId == me.Id);
                if (inv.AcceptedAt is not null && alreadyMember)
                    return new AcceptResult(inv.OrgId, inv.ProjectGrants.Select(g => g.ProjectId).ToList(), []); // idempotent (AC-ORG-010.1)
                if (inv.AcceptedAt is not null || inv.RevokedAt is not null || inv.ExpiresAt <= ctx.Now)
                    throw ApiProblem.Gone("INVITATION_INVALID", "Convite inválido ou expirado.");

                inv.AcceptedAt = ctx.Now;
                if (!alreadyMember) ctx.Db.OrgMembers.Add(new OrgMember { OrgId = inv.OrgId, UserId = me.Id, Role = inv.OrgRole, JoinedAt = ctx.Now });
                me.LastOrgId = inv.OrgId;
                await ctx.Db.SaveChangesAsync();

                var granted = new List<Guid>();
                var skipped = new List<Guid>();
                foreach (var g in inv.ProjectGrants.OrderBy(g => g.ProjectId))
                {
                    var project = await ctx.LockProjectAsync(g.ProjectId);
                    if (project.ArchivedAt is not null) { skipped.Add(g.ProjectId); continue; } // BR-ORG-007
                    await Membership.GrantAsync(ctx, g.ProjectId, me.Id, g.Role, notify: true);
                    granted.Add(g.ProjectId);
                }
                return new AcceptResult(inv.OrgId, granted, skipped);
            }));
    }

    private static async Task<Invitation> LoadManageable(CommandContext ctx, Guid orgId, Guid id)
    {
        var role = await ctx.Access.RequireOrgAsync(ctx.UserId, orgId, OrgRole.Member);
        var inv = await ctx.Db.Invitations.SingleOrDefaultAsync(i => i.Id == id && i.OrgId == orgId && i.AcceptedAt == null && i.RevokedAt == null)
                  ?? throw ApiProblem.NotFound("Convite");
        if (role < OrgRole.Admin && inv.InvitedBy != ctx.UserId) throw ApiProblem.Forbidden();
        return inv;
    }

    private static async Task<Invitation> FindValidAsync(AppDbContext db, string token, DateTimeOffset now)
    {
        var hash = Hash(token);
        var inv = await db.Invitations.AsNoTracking().SingleOrDefaultAsync(i => i.TokenHash == hash);
        if (inv is null || inv.AcceptedAt is not null || inv.RevokedAt is not null || inv.ExpiresAt <= now)
            throw ApiProblem.Gone("INVITATION_INVALID", "Convite inválido ou expirado.");
        return inv;
    }

    private static (string Token, string Hash) NewToken()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (token, Hash(token));
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Mask(string email)
    {
        var at = email.IndexOf('@');
        return at <= 1 ? "***" + email[Math.Max(at, 0)..] : email[0] + new string('*', Math.Min(at - 1, 6)) + email[at..];
    }

    private static InvitationDto ToDto(Invitation i) => new(i.Id, i.Email, i.OrgRole, i.ProjectGrants, i.CreatedAt, i.ExpiresAt);
}
