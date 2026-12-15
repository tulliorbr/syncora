using System.Text.RegularExpressions;

namespace Syncora.Domain;

public static partial class MentionParser
{
    public const int MaxMentions = 20;

    [GeneratedRegex(@"@\[(?<name>[^\]\r\n]{1,80})\]\((?<id>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\)", RegexOptions.CultureInvariant)]
    private static partial Regex MentionRegex();

    /// <summary>Distinct mentioned user ids in order of appearance, capped at <see cref="MaxMentions"/>.</summary>
    public static IReadOnlyList<Guid> Parse(string? body)
    {
        if (string.IsNullOrEmpty(body)) return [];
        var ids = new List<Guid>();
        foreach (Match m in MentionRegex().Matches(body))
        {
            var id = Guid.Parse(m.Groups["id"].Value);
            if (!ids.Contains(id)) ids.Add(id);
            if (ids.Count == MaxMentions) break;
        }
        return ids;
    }
}
