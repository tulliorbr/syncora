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

/// <summary>BR-AUTH-003: length policy (via options) + not equal to e-mail + not a common password.</summary>
public sealed class PasswordPolicyValidator : IPasswordValidator<AppUser>
{
    // A small embedded list of the most common passwords that satisfy the length rule.
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "1234567890", "12345678910", "123456789a", "qwertyuiop", "password123", "password12", "1q2w3e4r5t", "iloveyou12",
        "senha12345", "senha123456", "mudar12345", "qwerty1234", "abcdefghij", "0123456789", "1111111111", "aaaaaaaaaa",
        "administrator", "passw0rd123", "welcome123", "letmein123", "football123", "princess123", "sunshine123",
        "q1w2e3r4t5", "zaq12wsxcde", "asdfghjkl1", "brasil2024", "brasil2025", "brasil2026", "123mudar123",
    };

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        if (password is null) return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordRequired", Description = "Senha obrigatória." }));
        if (password.Length > Domain.Limits.PasswordMax)
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordTooLong", Description = $"Máximo de {Domain.Limits.PasswordMax} caracteres." }));
        if (user.Email is not null && string.Equals(password, user.Email, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordEqualsEmail", Description = "A senha não pode ser igual ao e-mail." }));
        if (Common.Contains(password))
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordTooCommon", Description = "Senha muito comum." }));
        return Task.FromResult(IdentityResult.Success);
    }
}
