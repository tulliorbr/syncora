using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Realtime;

namespace Syncora.Api.Modules.Identity;

public sealed class AppClaimsFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(CurrentUser.DisplayNameClaim, user.DisplayName));
        identity.AddClaim(new Claim(CollabHub.AvatarColorClaim, user.AvatarColor));
        return identity;
    }
}

/// <summary>BR-AUTH-003: <see cref="Domain.PasswordPolicy"/> (length + composition) + not equal to e-mail + not a common password.</summary>
public sealed class PasswordPolicyValidator : IPasswordValidator<AppUser>
{
    // The most common passwords that still satisfy every composition rule (BR-AUTH-003): predictable 'Word@digits' patterns.
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "Senha@12345", "Senha@123456", "Senha@2025", "Senha@2026", "Mudar@12345", "Mudar@123456", "Admin@12345", "Admin@123456",
        "Password@123", "Password@1234", "P@ssw0rd123", "P@ssword123", "Qwerty@12345", "Welcome@123", "Brasil@2025", "Brasil@2026",
        "Abc@1234567", "Teste@12345", "Teste@123456", "Syncora@123", "Syncora@2026", "Mudar@2026", "Acesso@12345", "Usuario@123",
    };

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        if (password is null) return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordRequired", Description = "Senha obrigatória." }));
        var rules = Domain.PasswordPolicy.Check(password);
        if (rules.Count > 0)
            return Task.FromResult(IdentityResult.Failed(rules.Select(r => new IdentityError { Code = r.Code, Description = r.Message }).ToArray()));
        if (user.Email is not null && string.Equals(password, user.Email, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordEqualsEmail", Description = "A senha não pode ser igual ao e-mail." }));
        if (Common.Contains(password))
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordTooCommon", Description = "Senha muito comum." }));
        return Task.FromResult(IdentityResult.Success);
    }
}
