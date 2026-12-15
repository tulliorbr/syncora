using Microsoft.AspNetCore.Identity;
using NpgsqlTypes;
using Syncora.Domain;

namespace Syncora.Api.Infrastructure.Persistence;

public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = "";
    public string AvatarColor { get; set; } = "#2563eb";
    public Guid? LastOrgId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Organization
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class OrgMember
{
    public Guid OrgId { get; set; }
    public Guid UserId { get; set; }
    public OrgRole Role { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
    public AppUser User { get; set; } = null!;
    public Organization Org { get; set; } = null!;
}

public sealed record ProjectGrant(Guid ProjectId, ProjectRole Role);

public sealed class Invitation
{
    public Guid Id { get; set; }
    public Guid OrgId { get; set; }
    public string Email { get; set; } = "";
    public OrgRole OrgRole { get; set; }
    public List<ProjectGrant> ProjectGrants { get; set; } = [];
    public string TokenHash { get; set; } = "";
    public Guid InvitedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class Project
{
    public Guid Id { get; set; }
    public Guid OrgId { get; set; }
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
    public string? Description { get; set; }
    public long EventSeq { get; set; }
    public long TaskSeq { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
}

public sealed class ProjectMember
{
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }
    public ProjectRole Role { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
    public AppUser User { get; set; } = null!;
}

public sealed class Board
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
}

public static class ColumnCategory
{
    public const string Todo = "todo", InProgress = "in_progress", Done = "done";
    public static readonly string[] All = [Todo, InProgress, Done];
}

public sealed class BoardColumn
{
    public Guid Id { get; set; }
    public Guid BoardId { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = ColumnCategory.Todo;
    public string Rank { get; set; } = "";
    public int? WipLimit { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset? ArchivedAt { get; set; }
}

public static class TaskPriority
{
    public static readonly string[] All = ["none", "low", "medium", "high", "urgent"];
    public static int Order(string p) => Array.IndexOf(All, p);
}

public sealed class TaskItem
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid BoardId { get; set; }
    public Guid ColumnId { get; set; }
    public long Number { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string Priority { get; set; } = "none";
    public DateOnly? DueDate { get; set; }
    public string Rank { get; set; } = "";
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public long Version { get; set; } = 1;
    public long TitleVersion { get; set; } = 1;
    public long DescriptionVersion { get; set; } = 1;
    public long PriorityVersion { get; set; } = 1;
    public long DueDateVersion { get; set; } = 1;
    public long PositionVersion { get; set; } = 1;
    public NpgsqlTsVector SearchVector { get; set; } = null!;
    public Project Project { get; set; } = null!;
    public List<TaskAssignee> Assignees { get; set; } = [];
    public List<TaskLabel> Labels { get; set; } = [];

    public TaskFieldVersions FieldVersions => new(TitleVersion, DescriptionVersion, PriorityVersion, DueDateVersion, PositionVersion);

    /// <summary>Bumps the entity version and stamps the changed groups with it (ADR-005).</summary>
    public void Touch(DateTimeOffset now, params TaskField[] changed)
    {
        Version++;
        UpdatedAt = now;
        foreach (var f in changed)
        {
            switch (f)
            {
                case TaskField.Title: TitleVersion = Version; break;
                case TaskField.Description: DescriptionVersion = Version; break;
                case TaskField.Priority: PriorityVersion = Version; break;
                case TaskField.DueDate: DueDateVersion = Version; break;
                case TaskField.Position: PositionVersion = Version; break;
            }
        }
    }
}

public sealed class TaskAssignee
{
    public Guid TaskId { get; set; }
    public Guid UserId { get; set; }
}

public sealed class Label
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "";
    public DateTimeOffset? ArchivedAt { get; set; }
}

public sealed class TaskLabel
{
    public Guid TaskId { get; set; }
    public Guid LabelId { get; set; }
}

public sealed class Comment
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid AuthorId { get; set; }
    public string? Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public long Version { get; set; } = 1;
    public AppUser Author { get; set; } = null!;
    public List<CommentMention> Mentions { get; set; } = [];
}

public sealed class CommentMention
{
    public Guid CommentId { get; set; }
    public Guid UserId { get; set; }
}

public static class OutboxStatus
{
    public const string Pending = "pending", Published = "published", DeadLetter = "dead_letter";
}

public sealed class ProjectEvent
{
    public Guid ProjectId { get; set; }
    public long Seq { get; set; }
    public Guid EventId { get; set; }
    public string Type { get; set; } = "";
    public Guid? ActorId { get; set; }
    public string ActorName { get; set; } = "";
    public string ResourceType { get; set; } = "";
    public Guid ResourceId { get; set; }
    public long? ResourceVersion { get; set; }
    public string? CommandId { get; set; }
    public string? CorrelationId { get; set; }
    public string Payload { get; set; } = "{}";
    public DateTimeOffset OccurredAt { get; set; }
    public string Status { get; set; } = OutboxStatus.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class ActivityEntry
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? TaskId { get; set; }
    public Guid EventId { get; set; }
    public Guid? ActorId { get; set; }
    public string ActorName { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Data { get; set; } = "{}";
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ProjectId { get; set; }
    public NotificationType Type { get; set; }
    public Guid EventId { get; set; }
    public string Data { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class IdempotencyRecord
{
    public Guid UserId { get; set; }
    public string Key { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public int StatusCode { get; set; }
    public string ResponseBody { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
