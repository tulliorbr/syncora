namespace Syncora.Domain;

public enum NotificationType { Mentioned = 1, TaskAssigned = 2, CommentOnAssignedTask = 3, AddedToProject = 4 }

public static class NotificationRules
{
    private static int Priority(NotificationType t) => t switch
    {
        NotificationType.Mentioned => 0,
        NotificationType.TaskAssigned => 1,
        NotificationType.CommentOnAssignedTask => 2,
        NotificationType.AddedToProject => 3,
        _ => 9,
    };

    /// <summary>
    /// BR-NOTIF-001/002/004: excludes the actor and non-members and keeps a single notification per
    /// recipient for a source event, choosing the highest-priority type.
    /// </summary>
    public static IReadOnlyDictionary<Guid, NotificationType> Resolve(
        Guid? actorId,
        IEnumerable<(Guid UserId, NotificationType Type)> candidates,
        Func<Guid, bool> hasProjectAccess)
    {
        var result = new Dictionary<Guid, NotificationType>();
        foreach (var (userId, type) in candidates)
        {
            if (userId == actorId || !hasProjectAccess(userId)) continue;
            if (!result.TryGetValue(userId, out var existing) || Priority(type) < Priority(existing))
                result[userId] = type;
        }
        return result;
    }
}
