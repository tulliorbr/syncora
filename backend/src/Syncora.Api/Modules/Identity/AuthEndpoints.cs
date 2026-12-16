using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Realtime;
using Syncora.Domain;

namespace Syncora.Api.Modules.Identity;

public sealed record SignupRequest(string? DisplayName, string? Email, string? Password);
public sealed record LoginRequest(string? Email, string? Password, bool RememberMe);
public sealed record UpdateMeRequest(string? DisplayName, Guid? LastOrgId);
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);
public sealed record MeOrg(Guid Id, string Name, string Slug, OrgRole Role);
public sealed record MeDto(Guid Id, string Email, string DisplayName, string AvatarColor, Guid? LastOrgId, IReadOnlyList<MeOrg> Orgs);

public static class AuthEndpoints
{
    public const string XsrfCookie = "XSRF-TOKEN";

    public static void Map(RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").AllowAnonymous().RequireRateLimiting("auth");

        auth.MapGet("/antiforgery", (HttpContext ctx, IAntiforgery af) =>
        {
            IssueXsrf(ctx, af);
            return Results.NoContent();
        });

        auth.MapPost("/signup", async (SignupRequest req, HttpContext ctx, UserManager<AppUser> users, SignInManager<AppUser> signIn,
            IAntiforgery af, AppDbContext db, TimeProvider clock) =>
        {
            var v = new Validator()
                .Text("displayName", req.DisplayName, 1, Limits.DisplayNameMax)
                .Text("email", req.Email, 3, 256)
                .Check(req.Email is null || (req.Email.Contains('@') && !req.Email.Trim().Contains(' ')), "email", "E-mail inválido.")
                .Check(req.Password is not null, "password", "Informe a senha.");
            foreach (var rule in req.Password is null ? [] : PasswordPolicy.Check(req.Password)) v.Check(false, "password", rule.Message);
            v.ThrowIfInvalid();

            var email = req.Email!.Trim().ToLowerInvariant();
            if (await users.FindByEmailAsync(email) is not null)
                throw ApiProblem.Conflict("EMAIL_TAKEN", "Este e-mail já está cadastrado.");

            var id = Guid.CreateVersion7();
            var user = new AppUser
            {
                Id = id,
                UserName = email,
                Email = email,
                DisplayName = req.DisplayName!.Trim(),
                AvatarColor = Text.AvatarColor(id),
                CreatedAt = clock.GetUtcNow(),
            };
            var result = await users.CreateAsync(user, req.Password!);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
                    throw ApiProblem.Conflict("EMAIL_TAKEN", "Este e-mail já está cadastrado.");
                throw ApiProblem.Validation(new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => e.Description).ToArray() });
            }

            await SignInAndRefreshXsrfAsync(ctx, signIn, af, user, persistent: false);
            return Results.Json(await MeAsync(db, user.Id), Json.Options, statusCode: 201);
        }).RequireRateLimiting("signup");

        auth.MapPost("/login", async (LoginRequest req, HttpContext ctx, UserManager<AppUser> users, SignInManager<AppUser> signIn,
            IAntiforgery af, AppDbContext db) =>
        {
            var email = req.Email?.Trim().ToLowerInvariant() ?? "";
            var user = await users.FindByEmailAsync(email);
            if (user is null || string.IsNullOrEmpty(req.Password))
                throw new ApiProblem(401, "INVALID_CREDENTIALS", "E-mail ou senha inválidos.");
            var result = await signIn.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);
            if (result.IsLockedOut) throw new ApiProblem(423, "LOCKED_OUT", "Conta temporariamente bloqueada. Tente novamente mais tarde.");
            if (!result.Succeeded) throw new ApiProblem(401, "INVALID_CREDENTIALS", "E-mail ou senha inválidos.");
            await SignInAndRefreshXsrfAsync(ctx, signIn, af, user, req.RememberMe);
            return Results.Json(await MeAsync(db, user.Id), Json.Options);
        });

        auth.MapPost("/logout", async (HttpContext ctx, SignInManager<AppUser> signIn, IAntiforgery af) =>
        {
            await signIn.SignOutAsync();
            ctx.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
            IssueXsrf(ctx, af);
            return Results.NoContent();
        });

        var me = api.MapGroup("/me");
        me.MapGet("", async (CurrentUser current, AppDbContext db) => Results.Json(await MeAsync(db, current.Id), Json.Options));

        me.MapPatch("", async (UpdateMeRequest req, CurrentUser current, AppDbContext db, UserManager<AppUser> users,
            SignInManager<AppUser> signIn, HttpContext ctx, IAntiforgery af) =>
        {
            var user = await users.FindByIdAsync(current.Id.ToString()) ?? throw ApiProblem.NotFound("Usuário");
            if (req.DisplayName is not null)
            {
                new Validator().Text("displayName", req.DisplayName, 1, Limits.DisplayNameMax).ThrowIfInvalid();
                user.DisplayName = req.DisplayName.Trim();
            }
            if (req.LastOrgId is { } orgId)
            {
                if (!await db.OrgMembers.AnyAsync(m => m.OrgId == orgId && m.UserId == user.Id)) throw ApiProblem.NotFound("Organização");
                user.LastOrgId = orgId;
            }
            await users.UpdateAsync(user);
            if (req.DisplayName is not null) await SignInAndRefreshXsrfAsync(ctx, signIn, af, user, persistent: false, refresh: true);
            return Results.Json(await MeAsync(db, user.Id), Json.Options);
        });

        me.MapPost("/password", async (ChangePasswordRequest req, CurrentUser current, UserManager<AppUser> users,
            SignInManager<AppUser> signIn, HttpContext ctx, IAntiforgery af, RealtimeAccessControl realtime) =>
        {
            var user = await users.FindByIdAsync(current.Id.ToString()) ?? throw ApiProblem.NotFound("Usuário");
            var pv = new Validator().Check(req.NewPassword is not null, "newPassword", "Informe a nova senha.");
            foreach (var rule in req.NewPassword is null ? [] : PasswordPolicy.Check(req.NewPassword)) pv.Check(false, "newPassword", rule.Message);
            pv.ThrowIfInvalid();
            var result = await users.ChangePasswordAsync(user, req.CurrentPassword ?? "", req.NewPassword!);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(e => e.Code == "PasswordMismatch")) throw new ApiProblem(401, "INVALID_CREDENTIALS", "Senha atual incorreta.");
                throw ApiProblem.Validation(new Dictionary<string, string[]> { ["newPassword"] = result.Errors.Select(e => e.Description).ToArray() });
            }
            // Security stamp changed: other sessions become invalid; this session gets a fresh cookie.
            await SignInAndRefreshXsrfAsync(ctx, signIn, af, user, persistent: false, refresh: true);
            realtime.DisconnectUser(user.Id);
            return Results.NoContent();
        });
    }

    public static void IssueXsrf(HttpContext ctx, IAntiforgery af)
    {
        var tokens = af.GetAndStoreTokens(ctx);
        ctx.Response.Cookies.Append(XsrfCookie, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            SameSite = SameSiteMode.Strict,
            Secure = ctx.Request.IsHttps,
            Path = "/",
        });
    }

    private static async Task SignInAndRefreshXsrfAsync(HttpContext ctx, SignInManager<AppUser> signIn, IAntiforgery af, AppUser user, bool persistent, bool refresh = false)
    {
        if (refresh) await signIn.RefreshSignInAsync(user);
        else await signIn.SignInAsync(user, isPersistent: persistent);
        ctx.User = await signIn.CreateUserPrincipalAsync(user);
        IssueXsrf(ctx, af);
    }

    public static async Task<MeDto> MeAsync(AppDbContext db, Guid userId)
    {
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        var orgs = await db.OrgMembers.AsNoTracking().Where(m => m.UserId == userId)
            .OrderBy(m => m.Org.Name).Select(m => new MeOrg(m.OrgId, m.Org.Name, m.Org.Slug, m.Role)).ToListAsync();
        return new MeDto(user.Id, user.Email!, user.DisplayName, user.AvatarColor, user.LastOrgId, orgs);
    }
}
