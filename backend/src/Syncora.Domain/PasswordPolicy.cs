namespace Syncora.Domain;

/// <summary>
/// BR-AUTH-003 (revised 2026-12-16 at the product owner's request): length plus composition rules.
/// Mirrored in frontend/src/lib/passwordPolicy.ts; both are checked against the same cases in tests.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = Limits.PasswordMin, MaxLength = Limits.PasswordMax;
    public const int MinDigits = 2, MinUppercase = 1, MinLowercase = 1, MinSpecial = 1;

    public sealed record Violation(string Code, string Message);

    /// <summary>Every rule the password breaks, in display order (empty when it is acceptable).</summary>
    public static IReadOnlyList<Violation> Check(string? password)
    {
        var p = password ?? "";
        var v = new List<Violation>();
        if (p.Length < MinLength) v.Add(new("PasswordTooShort", $"Use pelo menos {MinLength} caracteres."));
        if (p.Length > MaxLength) v.Add(new("PasswordTooLong", $"Use no máximo {MaxLength} caracteres."));
        if (Tally(p, char.IsUpper) < MinUppercase) v.Add(new("PasswordRequiresUpper", "Inclua pelo menos uma letra maiúscula."));
        if (Tally(p, char.IsLower) < MinLowercase) v.Add(new("PasswordRequiresLower", "Inclua pelo menos uma letra minúscula."));
        if (Tally(p, char.IsAsciiDigit) < MinDigits) v.Add(new("PasswordRequiresDigit", $"Inclua pelo menos {MinDigits} números."));
        if (Tally(p, IsSpecial) < MinSpecial) v.Add(new("PasswordRequiresSpecial", "Inclua pelo menos um caractere especial (ex.: ! @ # $ %)."));
        return v;
    }

    private static int Tally(string s, Func<char, bool> predicate)
    {
        var n = 0;
        foreach (var c in s) if (predicate(c)) n++;
        return n;
    }

    /// <summary>Anything that is not a letter, digit or whitespace counts as special.</summary>
    public static bool IsSpecial(char c) => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c);
}
