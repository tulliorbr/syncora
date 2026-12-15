using Syncora.Domain;

namespace Syncora.Api.Shared;

public sealed record FieldVersionsDto(long Title, long Description, long Priority, long DueDate, long Position);

public sealed record TaskDto(
    Guid Id, Guid ProjectId, Guid BoardId, Guid ColumnId, long Number, string Key, string Title, string? Description,
    string Priority, DateOnly? DueDate, string Rank, IReadOnlyList<Guid> AssigneeIds, IReadOnlyList<Guid> LabelIds,
    int CommentCount, Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? CompletedAt,
    DateTimeOffset? ArchivedAt, long Version, FieldVersionsDto FieldVersions);

public sealed record ColumnDto(Guid Id, Guid BoardId, string Name, string Category, string Rank, int? WipLimit, DateTimeOffset? ArchivedAt, long Version);

public sealed record BoardDto(Guid Id, Guid ProjectId, string Name, DateTimeOffset? ArchivedAt, long Version);

public sealed record LabelDto(Guid Id, Guid ProjectId, string Name, string Color, DateTimeOffset? ArchivedAt);

public sealed record ProjectDto(Guid Id, Guid OrgId, string Name, string Key, string? Description, DateTimeOffset CreatedAt, DateTimeOffset? ArchivedAt, long Version, bool KeyLocked);

public sealed record MemberDto(Guid UserId, string DisplayName, string Email, string AvatarColor, ProjectRole Role, string Via);

public sealed record CommentDto(Guid Id, Guid TaskId, Guid AuthorId, string AuthorName, string? Body, DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt, DateTimeOffset? DeletedAt, long Version, IReadOnlyList<Guid> Mentions);

public sealed record UserSummary(Guid UserId, string DisplayName, string AvatarColor);

public sealed record Mutation<T>(T Data, long Seq);
