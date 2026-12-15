using System.Text;

namespace Syncora.Domain;

/// <summary>
/// Fractional indexing over base-62 digits (ADR-006). A rank is a non-empty string of
/// digits <c>0-9A-Za-z</c> with no trailing '0'. Ordinal string order equals logical order.
/// </summary>
public static class Rank
{
    public const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const int Base = 62;

    /// <summary>Length above which a column should be rebalanced.</summary>
    public const int RebalanceThreshold = 32;

    public static string Between(string? before, string? after)
    {
        if (before is not null) Validate(before);
        if (after is not null) Validate(after);
        if (before is not null && after is not null && string.CompareOrdinal(before, after) >= 0)
            throw new ArgumentException($"Rank '{before}' must be lower than '{after}'.");
        return Midpoint(before ?? string.Empty, after);
    }

    public static bool IsValid(string? rank)
    {
        if (string.IsNullOrEmpty(rank) || rank[^1] == '0') return false;
        foreach (var c in rank) if (Digits.IndexOf(c, StringComparison.Ordinal) < 0) return false;
        return true;
    }

    /// <summary>Evenly spaced ranks for <paramref name="count"/> items (used by rebalancing and seeding).</summary>
    public static IReadOnlyList<string> Spread(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var result = new List<string>(count);
        if (count == 0) return result;
        var width = 1;
        while (Math.Pow(Base, width) < (count + 1) * 4.0) width++;
        var space = (decimal)Math.Pow(Base, width);
        for (var i = 1; i <= count; i++)
        {
            var value = (long)Math.Floor(space * i / (count + 1));
            var chars = new char[width];
            for (var p = width - 1; p >= 0; p--)
            {
                chars[p] = Digits[(int)(value % Base)];
                value /= Base;
            }
            result.Add(new string(chars).TrimEnd('0'));
        }
        return result;
    }

    private static void Validate(string rank)
    {
        if (!IsValid(rank)) throw new ArgumentException($"Invalid rank '{rank}'.", nameof(rank));
    }

    private static int Value(char c) => Digits.IndexOf(c, StringComparison.Ordinal);

    // a < b as fractions; a may be "" (zero); b == null means one (upper bound).
    private static string Midpoint(string a, string? b)
    {
        if (b is not null)
        {
            var n = 0;
            while (n < b.Length && (n < a.Length ? a[n] : '0') == b[n]) n++;
            if (n > 0)
            {
                var restA = n < a.Length ? a[n..] : string.Empty;
                return b[..n] + Midpoint(restA, b[n..]);
            }
        }

        var digitA = a.Length > 0 ? Value(a[0]) : 0;
        var digitB = b is not null ? Value(b[0]) : Base;
        if (digitB - digitA > 1)
        {
            return Digits[(digitA + digitB + 1) / 2].ToString();
        }

        if (b is not null && b.Length > 1)
        {
            return b[..1];
        }

        return new StringBuilder().Append(Digits[digitA]).Append(Midpoint(a.Length > 0 ? a[1..] : string.Empty, null)).ToString();
    }
}
