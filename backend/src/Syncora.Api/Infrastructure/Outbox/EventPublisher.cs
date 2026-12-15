using Microsoft.AspNetCore.SignalR;
using Syncora.Api.Realtime;

namespace Syncora.Api.Infrastructure.Outbox;

/// <summary>Abstraction over the transport, so tests can inject failures (SPEC-EVT §4).</summary>
public interface IEventPublisher
{
    Task PublishAsync(EventEnvelope envelope, IReadOnlyList<(Guid UserId, NotificationDto Notification)> notifications, CancellationToken ct);
}

public sealed class HubEventPublisher(IHubContext<CollabHub> hub) : IEventPublisher
{
    public async Task PublishAsync(EventEnvelope envelope, IReadOnlyList<(Guid UserId, NotificationDto Notification)> notifications, CancellationToken ct)
    {
        await hub.Clients.Group(CollabHub.ProjectGroup(envelope.ProjectId)).SendAsync("event", envelope, ct);
        foreach (var (userId, notification) in notifications)
            await hub.Clients.User(userId.ToString()).SendAsync("notification", notification, ct);
    }
}
