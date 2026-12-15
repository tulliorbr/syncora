using Microsoft.AspNetCore.SignalR;

namespace Syncora.Api.Realtime;

/// <summary>Periodically expires presence (heartbeat TTL and offline grace) and broadcasts the changes.</summary>
public sealed class PresenceSweeper(PresenceTracker presence, IHubContext<CollabHub> hub, TimeProvider clock, ILogger<PresenceSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await SweepOnceAsync(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Presence sweep failed"); }
        }
    }

    public async Task SweepOnceAsync()
    {
        var result = presence.Sweep();
        foreach (var projectId in result.ChangedProjects)
            await hub.Clients.Group(CollabHub.ProjectGroup(projectId)).SendAsync("presence", new { projectId, users = presence.Users(projectId) });
        foreach (var (scope, id) in result.ChangedViews)
            await CollabHub.BroadcastViewersAsync(hub.Clients, scope, id, presence);
    }
}

/// <summary>Applies access revocation to live connections (BR-AUTH-020, FR-RT-011).</summary>
public sealed class RealtimeAccessControl(ConnectionRegistry registry, PresenceTracker presence, IHubContext<CollabHub> hub)
{
    public async Task RevokeProjectAsync(Guid userId, Guid projectId)
    {
        foreach (var connectionId in registry.ConnectionsOf(userId, projectId))
        {
            await hub.Groups.RemoveFromGroupAsync(connectionId, CollabHub.ProjectGroup(projectId));
            registry.LeaveProject(connectionId, projectId);
            var (board, task) = registry.ViewOf(connectionId);
            if (board is { } b)
            {
                await hub.Groups.RemoveFromGroupAsync(connectionId, CollabHub.BoardGroup(b));
                registry.SetBoard(connectionId, null);
                if (presence.ClearViewing("board", b, connectionId)) await CollabHub.BroadcastViewersAsync(hub.Clients, "board", b, presence);
            }
            if (task is { } t)
            {
                await hub.Groups.RemoveFromGroupAsync(connectionId, CollabHub.TaskGroup(t));
                registry.SetTask(connectionId, null);
                if (presence.ClearViewing("task", t, connectionId)) await CollabHub.BroadcastViewersAsync(hub.Clients, "task", t, presence);
            }
        }
        if (presence.RemoveUser(projectId, userId))
            await hub.Clients.Group(CollabHub.ProjectGroup(projectId)).SendAsync("presence", new { projectId, users = presence.Users(projectId) });
        await hub.Clients.User(userId.ToString()).SendAsync("accessRevoked", new { projectId });
    }

    public void DisconnectUser(Guid userId) => registry.AbortAll(userId);

    public Task NotifyUserAsync(Guid userId, string method, object payload) =>
        hub.Clients.User(userId.ToString()).SendAsync(method, payload);
}
