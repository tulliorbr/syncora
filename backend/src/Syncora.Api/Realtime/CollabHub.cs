using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Observability;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Domain;

namespace Syncora.Api.Realtime;

public sealed record JoinResult(Guid ProjectId, long CurrentSeq, IReadOnlyList<PresenceUser> Presence);
public sealed record ViewersResult(IReadOnlyList<PresenceUser> Viewers);

/// <summary>Realtime hub (SPEC-RT §4). Mutations never go through the hub (ADR-002).</summary>
[Authorize]
public sealed class CollabHub(
    ConnectionRegistry registry,
    PresenceTracker presence,
    AppDbContext db,
    ProjectAccess access,
    Telemetry telemetry,
    ILogger<CollabHub> logger) : Hub
{
    public const string AvatarColorClaim = "avatar_color";

    public static string ProjectGroup(Guid id) => $"project:{id}";
    public static string BoardGroup(Guid id) => $"board:{id}";
    public static string TaskGroup(Guid id) => $"task:{id}";

    private Guid UserId => CurrentUser.IdOf(Context.User!);

    private PresenceUser Me => new(UserId,
        Context.User!.FindFirstValue(CurrentUser.DisplayNameClaim) ?? "",
        Context.User!.FindFirstValue(AvatarColorClaim) ?? Text.AvatarColor(UserId));

    public override async Task OnConnectedAsync()
    {
        var count = registry.Add(Context.ConnectionId, UserId, Context);
        presence.Heartbeat(Context.ConnectionId);
        telemetry.Connects.Add(1);
        telemetry.ActiveConnections.Add(1);
        if (count > Limits.MaxConnectionsPerUser)
        {
            logger.LogWarning("User {UserId} exceeded the connection limit", UserId);
            await Clients.Caller.SendAsync("error", new { code = "too_many_connections" });
            Context.Abort();
        }
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        telemetry.Disconnects.Add(1, new KeyValuePair<string, object?>("reason", exception is null ? "closed" : "error"));
        telemetry.ActiveConnections.Add(-1);
        await ClearViewAsync("board");
        await ClearViewAsync("task");
        foreach (var projectId in registry.ProjectsOf(Context.ConnectionId))
            presence.Leave(projectId, Context.ConnectionId, immediate: false);
        registry.Remove(Context.ConnectionId);
        presence.Forget(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    public async Task<JoinResult> JoinProject(Guid projectId)
    {
        var role = await access.RoleAsync(UserId, projectId);
        if (role is null)
        {
            telemetry.JoinDenied.Add(1);
            throw new HubException("forbidden");
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, ProjectGroup(projectId));
        // Re-check after joining to close the race with a concurrent revocation (SPEC-RT §10).
        if (await access.RoleAsync(UserId, projectId) is null)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, ProjectGroup(projectId));
            throw new HubException("forbidden");
        }
        registry.JoinProject(Context.ConnectionId, projectId);
        var seq = await db.Projects.Where(p => p.Id == projectId).Select(p => p.EventSeq).SingleAsync();
        if (presence.Join(projectId, Context.ConnectionId, Me))
            await Clients.Group(ProjectGroup(projectId)).SendAsync("presence", new { projectId, users = presence.Users(projectId) });
        return new JoinResult(projectId, seq, presence.Users(projectId));
    }

    public async Task LeaveProject(Guid projectId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, ProjectGroup(projectId));
        registry.LeaveProject(Context.ConnectionId, projectId);
        if (presence.Leave(projectId, Context.ConnectionId, immediate: true))
            await Clients.Group(ProjectGroup(projectId)).SendAsync("presence", new { projectId, users = presence.Users(projectId) });
    }

    public async Task<ViewersResult> ViewBoard(Guid? boardId)
    {
        if (boardId is { } id)
        {
            var projectId = await db.Boards.Where(b => b.Id == id).Select(b => (Guid?)b.ProjectId).FirstOrDefaultAsync();
            if (projectId is null || !registry.HasJoined(Context.ConnectionId, projectId.Value)) throw new HubException("forbidden");
        }
        return await SwitchViewAsync("board", boardId);
    }

    public async Task<ViewersResult> ViewTask(Guid? taskId)
    {
        if (taskId is { } id)
        {
            var projectId = await db.Tasks.Where(t => t.Id == id).Select(t => (Guid?)t.ProjectId).FirstOrDefaultAsync();
            if (projectId is null || !registry.HasJoined(Context.ConnectionId, projectId.Value)) throw new HubException("forbidden");
        }
        return await SwitchViewAsync("task", taskId);
    }

    public void Heartbeat() => presence.Heartbeat(Context.ConnectionId);

    private async Task<ViewersResult> SwitchViewAsync(string scope, Guid? id)
    {
        var (previous, changed) = scope == "board" ? registry.SetBoard(Context.ConnectionId, id) : registry.SetTask(Context.ConnectionId, id);
        if (changed && previous is { } prev)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(scope, prev));
            if (presence.ClearViewing(scope, prev, Context.ConnectionId)) await BroadcastViewersAsync(Clients, scope, prev, presence);
        }
        if (id is not { } current) return new ViewersResult([]);
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(scope, current));
        if (presence.SetViewing(scope, current, Context.ConnectionId, Me)) await BroadcastViewersAsync(Clients, scope, current, presence);
        return new ViewersResult(presence.Viewers(scope, current));
    }

    private async Task ClearViewAsync(string scope)
    {
        var (board, task) = registry.ViewOf(Context.ConnectionId);
        var id = scope == "board" ? board : task;
        if (id is { } prev && presence.ClearViewing(scope, prev, Context.ConnectionId))
            await BroadcastViewersAsync(Clients, scope, prev, presence);
    }

    public static string Group(string scope, Guid id) => scope == "board" ? BoardGroup(id) : TaskGroup(id);

    public static Task BroadcastViewersAsync(IHubClients<IClientProxy> clients, string scope, Guid id, PresenceTracker presence) =>
        clients.Group(Group(scope, id)).SendAsync("viewers", new { scope, id, users = presence.Viewers(scope, id) });
}
