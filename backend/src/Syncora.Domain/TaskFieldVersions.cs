namespace Syncora.Domain;

/// <summary>Field groups that are versioned independently (ADR-005 / BR-TASK-010).</summary>
public enum TaskField { Title, Description, Priority, DueDate, Position }

/// <summary>Version at which each field group was last modified.</summary>
public sealed record TaskFieldVersions(long Title, long Description, long Priority, long DueDate, long Position)
{
    public static TaskFieldVersions Initial(long version) => new(version, version, version, version, version);

    public long this[TaskField field] => field switch
    {
        TaskField.Title => Title,
        TaskField.Description => Description,
        TaskField.Priority => Priority,
        TaskField.DueDate => DueDate,
        TaskField.Position => Position,
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    public TaskFieldVersions With(TaskField field, long version) => field switch
    {
        TaskField.Title => this with { Title = version },
        TaskField.Description => this with { Description = version },
        TaskField.Priority => this with { Priority = version },
        TaskField.DueDate => this with { DueDate = version },
        TaskField.Position => this with { Position = version },
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };
}

public static class ConflictDetector
{
    /// <summary>A requested group conflicts iff it was modified after the client's base version.</summary>
    public static IReadOnlyList<TaskField> Detect(TaskFieldVersions current, long baseVersion, IEnumerable<TaskField> requested) =>
        requested.Distinct().Where(f => current[f] > baseVersion).OrderBy(f => f).ToList();
}
