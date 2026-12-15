using System.Text.Json;
using Syncora.Api.Infrastructure.Persistence;

namespace Syncora.Api.Infrastructure.Outbox;

public sealed record ActorRef(Guid? UserId, string DisplayName);
public sealed record ResourceRef(string Type, Guid Id, long? Version);

/// <summary>Wire format of a domain event (SPEC-RT §6).</summary>
public sealed record EventEnvelope(
    Guid EventId, string Type, int Version, Guid ProjectId, long Seq, DateTimeOffset OccurredAt,
    ActorRef Actor, ResourceRef Resource, string? CommandId, string? CorrelationId, JsonElement Payload)
{
    public static EventEnvelope From(ProjectEvent e) => new(
        e.EventId, e.Type, 1, e.ProjectId, e.Seq, e.OccurredAt,
        new ActorRef(e.ActorId, e.ActorName), new ResourceRef(e.ResourceType, e.ResourceId, e.ResourceVersion),
        e.CommandId, e.CorrelationId, JsonDocument.Parse(e.Payload).RootElement.Clone());
}

public sealed record NotificationDto(Guid Id, Guid ProjectId, string Type, Guid EventId, JsonElement Data, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt)
{
    public static NotificationDto From(Notification n) =>
        new(n.Id, n.ProjectId, n.Type.ToString(), n.EventId, JsonDocument.Parse(n.Data).RootElement.Clone(), n.CreatedAt, n.ReadAt);
}
