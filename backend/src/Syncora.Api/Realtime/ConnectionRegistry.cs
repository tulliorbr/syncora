using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace Syncora.Api.Realtime;

/// <summary>Tracks user → connections → joined projects, for revocation and connection limits (ADR-007 for scale-out).</summary>
public sealed class ConnectionRegistry
{
    private sealed class Entry(Guid userId, HubCallerContext? context)
    {
        public Guid UserId { get; } = userId;
        public HubCallerContext? Context { get; } = context;
        public HashSet<Guid> Projects { get; } = [];
        public Guid? Board { get; set; }
        public Guid? Task { get; set; }
    }

    private readonly ConcurrentDictionary<string, Entry> _connections = new();
    private readonly Lock _lock = new();

    public int Add(string connectionId, Guid userId, HubCallerContext? context = null)
    {
        lock (_lock)
        {
            _connections[connectionId] = new Entry(userId, context);
            return _connections.Values.Count(e => e.UserId == userId);
        }
    }

    public void Remove(string connectionId) => _connections.TryRemove(connectionId, out _);

    public Guid? UserOf(string connectionId) => _connections.TryGetValue(connectionId, out var e) ? e.UserId : null;

    public void JoinProject(string connectionId, Guid projectId)
    {
        lock (_lock) if (_connections.TryGetValue(connectionId, out var e)) e.Projects.Add(projectId);
    }

    public void LeaveProject(string connectionId, Guid projectId)
    {
        lock (_lock) if (_connections.TryGetValue(connectionId, out var e)) e.Projects.Remove(projectId);
    }

    public IReadOnlyList<Guid> ProjectsOf(string connectionId)
    {
        lock (_lock) return _connections.TryGetValue(connectionId, out var e) ? e.Projects.ToList() : [];
    }

    public bool HasJoined(string connectionId, Guid projectId)
    {
        lock (_lock) return _connections.TryGetValue(connectionId, out var e) && e.Projects.Contains(projectId);
    }

    public (Guid? Previous, bool Changed) SetBoard(string connectionId, Guid? boardId)
    {
        lock (_lock)
        {
            if (!_connections.TryGetValue(connectionId, out var e)) return (null, false);
            var prev = e.Board; e.Board = boardId; return (prev, prev != boardId);
        }
    }

    public (Guid? Previous, bool Changed) SetTask(string connectionId, Guid? taskId)
    {
        lock (_lock)
        {
            if (!_connections.TryGetValue(connectionId, out var e)) return (null, false);
            var prev = e.Task; e.Task = taskId; return (prev, prev != taskId);
        }
    }

    public (Guid? Board, Guid? Task) ViewOf(string connectionId)
    {
        lock (_lock) return _connections.TryGetValue(connectionId, out var e) ? (e.Board, e.Task) : (null, null);
    }

    public IReadOnlyList<string> ConnectionsOf(Guid userId, Guid? projectId = null)
    {
        lock (_lock)
            return _connections.Where(kv => kv.Value.UserId == userId && (projectId is null || kv.Value.Projects.Contains(projectId.Value)))
                .Select(kv => kv.Key).ToList();
    }

    public IReadOnlyList<string> AllConnectionsOf(Guid userId) => ConnectionsOf(userId);

    /// <summary>Closes every connection of the user (password change / session revocation).</summary>
    public void AbortAll(Guid userId)
    {
        List<HubCallerContext> contexts;
        lock (_lock) contexts = _connections.Values.Where(e => e.UserId == userId && e.Context is not null).Select(e => e.Context!).ToList();
        foreach (var c in contexts) c.Abort();
    }
}
