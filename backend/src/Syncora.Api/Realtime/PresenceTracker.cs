namespace Syncora.Api.Realtime;

public sealed record PresenceUser(Guid UserId, string DisplayName, string AvatarColor);

public sealed class PresenceOptions
{
    public TimeSpan HeartbeatTtl { get; set; } = TimeSpan.FromSeconds(45);
    public TimeSpan OfflineGrace { get; set; } = TimeSpan.FromSeconds(10);
}

public sealed record SweepResult(IReadOnlyCollection<Guid> ChangedProjects, IReadOnlyCollection<(string Scope, Guid Id)> ChangedViews, IReadOnlyCollection<string> StaleConnections);

/// <summary>
/// Ephemeral presence (SPEC-PRES): users per project with multi-tab dedup, offline grace (BR-PRES-003) and heartbeat TTL
/// (BR-PRES-001); viewers per board/task. In-memory, behind a lock; never touches the database.
/// </summary>
public sealed class PresenceTracker(TimeProvider clock, PresenceOptions options)
{
    private sealed class Conn(PresenceUser user, DateTimeOffset lastSeen)
    {
        public PresenceUser User { get; } = user;
        public DateTimeOffset LastSeen { get; set; } = lastSeen;
    }

    private readonly Dictionary<Guid, Dictionary<string, Conn>> _projects = [];
    private readonly Dictionary<Guid, Dictionary<Guid, (PresenceUser User, DateTimeOffset Until)>> _grace = [];
    private readonly Dictionary<(string, Guid), Dictionary<string, PresenceUser>> _views = [];
    private readonly Dictionary<string, DateTimeOffset> _lastSeen = [];
    private readonly Lock _lock = new();

    /// <returns>true when the visible user list of the project changed.</returns>
    public bool Join(Guid projectId, string connectionId, PresenceUser user)
    {
        lock (_lock)
        {
            var before = UsersInternal(projectId).Select(u => u.UserId).ToHashSet();
            var conns = _projects.TryGetValue(projectId, out var c) ? c : _projects[projectId] = [];
            var now = clock.GetUtcNow();
            conns[connectionId] = new Conn(user, now);
            _lastSeen[connectionId] = now;
            if (_grace.TryGetValue(projectId, out var g)) g.Remove(user.UserId);
            return !before.SetEquals(UsersInternal(projectId).Select(u => u.UserId));
        }
    }

    /// <summary>Removes a connection. With grace, the user stays visible for <see cref="PresenceOptions.OfflineGrace"/>.</summary>
    public bool Leave(Guid projectId, string connectionId, bool immediate)
    {
        lock (_lock)
        {
            if (!_projects.TryGetValue(projectId, out var conns) || !conns.Remove(connectionId, out var conn)) return false;
            var stillConnected = conns.Values.Any(x => x.User.UserId == conn.User.UserId);
            if (stillConnected) return false;
            if (immediate) return true;
            var grace = _grace.TryGetValue(projectId, out var g) ? g : _grace[projectId] = [];
            grace[conn.User.UserId] = (conn.User, clock.GetUtcNow() + options.OfflineGrace);
            return false;
        }
    }

    /// <summary>Immediate removal of every connection of a user from a project (access revoked, BR-PRES / FR-PRES-008).</summary>
    public bool RemoveUser(Guid projectId, Guid userId)
    {
        lock (_lock)
        {
            var changed = false;
            if (_projects.TryGetValue(projectId, out var conns))
                foreach (var key in conns.Where(kv => kv.Value.User.UserId == userId).Select(kv => kv.Key).ToList()) { conns.Remove(key); changed = true; }
            if (_grace.TryGetValue(projectId, out var g)) changed |= g.Remove(userId);
            return changed;
        }
    }

    public void Heartbeat(string connectionId)
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            _lastSeen[connectionId] = now;
            foreach (var conns in _projects.Values)
                if (conns.TryGetValue(connectionId, out var c)) c.LastSeen = now;
        }
    }

    public void Forget(string connectionId)
    {
        lock (_lock) _lastSeen.Remove(connectionId);
    }

    public IReadOnlyList<PresenceUser> Users(Guid projectId)
    {
        lock (_lock) return UsersInternal(projectId);
    }

    private List<PresenceUser> UsersInternal(Guid projectId)
    {
        var users = new Dictionary<Guid, PresenceUser>();
        if (_projects.TryGetValue(projectId, out var conns))
            foreach (var c in conns.Values) users.TryAdd(c.User.UserId, c.User);
        if (_grace.TryGetValue(projectId, out var g))
            foreach (var (id, entry) in g) users.TryAdd(id, entry.User);
        return users.Values.OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public bool SetViewing(string scope, Guid id, string connectionId, PresenceUser user)
    {
        lock (_lock)
        {
            var viewers = _views.TryGetValue((scope, id), out var v) ? v : _views[(scope, id)] = [];
            var before = viewers.Values.Any(x => x.UserId == user.UserId);
            viewers[connectionId] = user;
            return !before;
        }
    }

    public bool ClearViewing(string scope, Guid id, string connectionId)
    {
        lock (_lock)
        {
            if (!_views.TryGetValue((scope, id), out var viewers) || !viewers.Remove(connectionId, out var user)) return false;
            if (viewers.Count == 0) _views.Remove((scope, id));
            return viewers.Values.All(x => x.UserId != user.UserId);
        }
    }

    public IReadOnlyList<PresenceUser> Viewers(string scope, Guid id)
    {
        lock (_lock)
            return _views.TryGetValue((scope, id), out var v)
                ? v.Values.DistinctBy(u => u.UserId).OrderBy(u => u.DisplayName, StringComparer.OrdinalIgnoreCase).ToList()
                : [];
    }

    /// <summary>Expires connections without heartbeat and users whose grace ended.</summary>
    public SweepResult Sweep()
    {
        lock (_lock)
        {
            var now = clock.GetUtcNow();
            var changedProjects = new HashSet<Guid>();
            var changedViews = new HashSet<(string, Guid)>();
            var stale = _lastSeen.Where(kv => now - kv.Value > options.HeartbeatTtl).Select(kv => kv.Key).ToList();

            foreach (var connectionId in stale)
            {
                _lastSeen.Remove(connectionId);
                foreach (var (projectId, conns) in _projects)
                {
                    if (!conns.Remove(connectionId, out var conn)) continue;
                    if (conns.Values.All(x => x.User.UserId != conn.User.UserId)) changedProjects.Add(projectId);
                }
                foreach (var (key, viewers) in _views)
                    if (viewers.Remove(connectionId)) changedViews.Add(key);
            }

            foreach (var (projectId, grace) in _grace)
                foreach (var userId in grace.Where(kv => kv.Value.Until <= now).Select(kv => kv.Key).ToList())
                {
                    grace.Remove(userId);
                    changedProjects.Add(projectId);
                }

            foreach (var key in _views.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList()) _views.Remove(key);
            return new SweepResult(changedProjects, changedViews, stale);
        }
    }
}
