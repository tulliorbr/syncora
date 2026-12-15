using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Syncora.Domain;

/// <summary>Domain limits from the business rules (BR-*).</summary>
public static class Limits
{
    public const int DisplayNameMax = 80;
    public const int OrgNameMin = 2, OrgNameMax = 80;
    public const int ProjectNameMax = 100, ProjectDescriptionMax = 2000;
    public const int BoardNameMax = 60, BoardsPerProject = 20;
    public const int ColumnNameMax = 50, ColumnsPerBoard = 30;
    public const int TaskTitleMax = 200, TaskDescriptionMax = 20_000;
    public const int AssigneesPerTask = 10, LabelsPerTask = 10, LabelsPerProject = 100, LabelNameMax = 30;
    public const int CommentBodyMax = 5000;
    public const int WipMin = 1, WipMax = 999;
    public const int SnapshotTaskLimit = 2000;
    public const int PasswordMin = 10, PasswordMax = 128;
    public const int MaxConnectionsPerUser = 10;
    public const int MembersPerProject = 200;
    public const int OrgsPerUser = 20;
}

public static partial class ProjectKey
{
    [GeneratedRegex("^[A-Z][A-Z0-9]{1,9}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();

    public static bool IsValid(string? key) => key is not null && KeyRegex().IsMatch(key);

    /// <summary>FR-PROJ-003: initials of words (or first letters) uppercased, 2..10 chars.</summary>
    public static string Suggest(string name)
    {
        var words = Text.RemoveDiacritics(name).ToUpperInvariant()
            .Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsAsciiLetterOrDigit).ToArray()))
            .Where(w => w.Length > 0)
            .ToList();
        string key;
        if (words.Count >= 2) key = string.Concat(words.Select(w => w[0]));
        else key = words.Count == 1 ? words[0] : "PRJ";
        key = new string(key.SkipWhile(c => !char.IsAsciiLetter(c)).ToArray());
        if (key.Length < 2) key = (key + "PRJ")[..3];
        return key.Length > 4 && words.Count < 2 ? key[..3] : key[..Math.Min(key.Length, 10)];
    }
}

public static class Text
{
    public static string RemoveDiacritics(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static bool HasControlChars(string value) => value.Any(c => char.IsControl(c) && c != '\n' && c != '\r' && c != '\t');

    /// <summary>Deterministic avatar colour from the user id (FR-AUTH-008).</summary>
    public static string AvatarColor(Guid userId)
    {
        string[] palette = ["#2563eb", "#7c3aed", "#db2777", "#dc2626", "#ea580c", "#ca8a04", "#16a34a", "#0d9488", "#0891b2", "#4f46e5", "#9333ea", "#be123c"];
        var bytes = userId.ToByteArray();
        return palette[bytes.Aggregate(0, (acc, b) => (acc * 31 + b) & 0x7fffffff) % palette.Length];
    }
}
