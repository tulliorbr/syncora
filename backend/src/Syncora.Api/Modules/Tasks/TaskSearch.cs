using System.Buffers.Text;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Shared;
using Syncora.Domain;

namespace Syncora.Api.Modules.Tasks;

/// <summary>FR-SRCH-004..006: full-text (accent/case-insensitive) + filters + sort, paginated.</summary>
public static class TaskSearch
{
    public static async Task<IResult> SearchAsync(Guid projectId, string? q, string? assignee, string? label, string? priority, string? due,
        Guid? boardId, Guid? columnId, string? archived, string? sort, string? cursor, int? limit, string? today,
        CurrentUser user, AppDbContext db, ProjectAccess access, TimeProvider clock)
    {
        await access.RequireAsync(user.Id, projectId, ProjectRole.Viewer);
        var take = Cursor.Limit(limit);
        var offset = DecodeOffset(cursor);
        var query = db.Tasks.AsNoTracking().Where(t => t.ProjectId == projectId);
        query = archived switch
        {
            "only" => query.Where(t => t.ArchivedAt != null),
            "include" or "true" => query,
            _ => query.Where(t => t.ArchivedAt == null),
        };
        if (boardId is { } b) query = query.Where(t => t.BoardId == b);
        if (columnId is { } c) query = query.Where(t => t.ColumnId == c);

        string? tsQuery = null;
        long? keyNumber = null;
        if (!string.IsNullOrWhiteSpace(q))
        {
            var key = await db.Projects.Where(p => p.Id == projectId).Select(p => p.Key).SingleAsync();
            var trimmed = q.Trim();
            if (trimmed.StartsWith(key + "-", StringComparison.OrdinalIgnoreCase) && long.TryParse(trimmed[(key.Length + 1)..], out var n)) keyNumber = n;
            var terms = Text.RemoveDiacritics(trimmed).ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(term => new string(term.Where(char.IsLetterOrDigit).ToArray()))
                .Where(term => term.Length > 0).Take(8).ToList();
            // Terms are reduced to letters/digits, so the to_tsquery input is always well-formed.
            if (terms.Count > 0) tsQuery = string.Join(" & ", terms.Select(term => term + ":*"));
            if (keyNumber is { } kn)
                query = tsQuery is null ? query.Where(t => t.Number == kn) : query.Where(t => t.Number == kn || t.SearchVector.Matches(EF.Functions.ToTsQuery("simple", tsQuery)));
            else if (tsQuery is not null) query = query.Where(t => t.SearchVector.Matches(EF.Functions.ToTsQuery("simple", tsQuery)));
            else query = query.Where(_ => false);
        }

        var assignees = Split(assignee);
        if (assignees.Count > 0)
        {
            var ids = assignees.Select(a => a == "me" ? user.Id : Guid.TryParse(a, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
            var none = assignees.Contains("none");
            query = query.Where(t => (none && !t.Assignees.Any()) || t.Assignees.Any(a => ids.Contains(a.UserId)));
        }
        var labels = Split(label).Select(l => Guid.TryParse(l, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
        if (labels.Count > 0) query = query.Where(t => t.Labels.Any(l => labels.Contains(l.LabelId)));
        var priorities = Split(priority).Where(TaskPriority.All.Contains).ToList();
        if (priorities.Count > 0) query = query.Where(t => priorities.Contains(t.Priority));
        var todayDate = DateOnly.TryParseExact(today, "yyyy-MM-dd", out var td) ? td : DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var dues = Split(due);
        if (dues.Count > 0)
        {
            var week = todayDate.AddDays(7);
            var overdue = dues.Contains("overdue");
            var soon = dues.Contains("week");
            var noDue = dues.Contains("none");
            query = query.Where(t => (overdue && t.DueDate < todayDate && t.CompletedAt == null)
                                     || (soon && t.DueDate >= todayDate && t.DueDate <= week)
                                     || (noDue && t.DueDate == null));
        }

        IOrderedQueryable<TaskItem> ordered = sort switch
        {
            "due" => query.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate),
            "priority" => query.OrderByDescending(t => t.Priority == "urgent" ? 4 : t.Priority == "high" ? 3 : t.Priority == "medium" ? 2 : t.Priority == "low" ? 1 : 0),
            "updated" => query.OrderByDescending(t => t.UpdatedAt),
            _ when keyNumber is not null && tsQuery is not null => query.OrderByDescending(t => t.Number == keyNumber).ThenByDescending(t => t.SearchVector.Rank(EF.Functions.ToTsQuery("simple", tsQuery))),
            _ when keyNumber is not null => query.OrderByDescending(t => t.Number == keyNumber),
            _ when tsQuery is not null => query.OrderByDescending(t => t.SearchVector.Rank(EF.Functions.ToTsQuery("simple", tsQuery))),
            _ => query.OrderByDescending(t => t.UpdatedAt),
        };
        var rows = await ordered.ThenByDescending(t => t.Id).Skip(offset).Take(take + 1).SelectTaskDtos(db, includeDescription: false).ToListAsync();
        var items = rows.Take(take).ToList();
        return Results.Json(new Page<TaskDto>(items, rows.Count > take ? EncodeOffset(offset + take) : null), Json.Options);
    }

    private static List<string> Split(string? value) =>
        string.IsNullOrWhiteSpace(value) ? [] : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string EncodeOffset(int offset) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"o:{offset}"));

    private static int DecodeOffset(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor)) return 0;
        try
        {
            var s = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor));
            return s.StartsWith("o:", StringComparison.Ordinal) && int.TryParse(s[2..], out var o) && o >= 0 ? o : throw new FormatException();
        }
        catch (FormatException)
        {
            throw ApiProblem.BadRequest("INVALID_CURSOR", "Cursor inválido.");
        }
    }
}
