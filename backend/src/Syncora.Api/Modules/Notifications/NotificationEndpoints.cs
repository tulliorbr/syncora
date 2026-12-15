using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Outbox;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Realtime;
using Syncora.Domain;

namespace Syncora.Api.Modules.Notifications;

public sealed record ReadAllRequest(DateTimeOffset? UpTo);

/// <summary>FR-NOTIF-003..008. Notifications of projects the user can no longer access are hidden (BR-NOTIF-004).</summary>
public static class NotificationEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/notifications", async (bool? unread, string? cursor, int? limit, CurrentUser user, AppDbContext db) =>
        {
            var take = Cursor.Limit(limit, 20);
            var query = Visible(db, user.Id);
            if (unread == true) query = query.Where(n => n.ReadAt == null);
            if (Cursor.Decode(cursor) is var (at, id))
                query = query.Where(n => n.CreatedAt < at || (n.CreatedAt == at && n.Id.CompareTo(id) < 0));
            var rows = await query.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(take + 1).ToListAsync();
            var items = rows.Take(take).Select(NotificationDto.From).ToList();
            return Results.Json(new Page<NotificationDto>(items, rows.Count > take ? Cursor.Encode(items[^1].CreatedAt, items[^1].Id) : null), Json.Options);
        });

        api.MapGet("/notifications/unread-count", async (CurrentUser user, AppDbContext db) =>
            Results.Json(new { count = await Visible(db, user.Id).CountAsync(n => n.ReadAt == null) }, Json.Options));

        api.MapPost("/notifications/{id:guid}/read", async (Guid id, CurrentUser user, AppDbContext db, TimeProvider clock, RealtimeAccessControl realtime) =>
        {
            var n = await db.Notifications.SingleOrDefaultAsync(x => x.Id == id && x.UserId == user.Id) ?? throw ApiProblem.NotFound("Notificação");
            if (n.ReadAt is null)
            {
                n.ReadAt = clock.GetUtcNow();
                await db.SaveChangesAsync();
                await realtime.NotifyUserAsync(user.Id, "notificationsRead", new { ids = new[] { id } });
            }
            return Results.NoContent();
        });

        api.MapPost("/notifications/read-all", async (ReadAllRequest req, CurrentUser user, AppDbContext db, TimeProvider clock, RealtimeAccessControl realtime) =>
        {
            // BR-NOTIF-007: only notifications created up to the client's cut-off are marked.
            var upTo = req.UpTo ?? clock.GetUtcNow();
            var now = clock.GetUtcNow();
            await db.Notifications.Where(n => n.UserId == user.Id && n.ReadAt == null && n.CreatedAt <= upTo)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now));
            await realtime.NotifyUserAsync(user.Id, "notificationsRead", new { upTo });
            return Results.NoContent();
        });
    }

    private static IQueryable<Notification> Visible(AppDbContext db, Guid userId) =>
        db.Notifications.AsNoTracking().Where(n => n.UserId == userId && db.Projects.Any(p => p.Id == n.ProjectId
            && db.OrgMembers.Any(m => m.OrgId == p.OrgId && m.UserId == userId
                && (m.Role == OrgRole.Owner || m.Role == OrgRole.Admin || db.ProjectMembers.Any(pm => pm.ProjectId == p.Id && pm.UserId == userId)))));
}

/// <summary>Operational endpoint to replay a dead-lettered event (SPEC-EVT §1). Disabled unless Admin:Enabled=true.</summary>
public static class AdminEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost("/admin/outbox/{projectId:guid}/{seq:long}/replay", async (Guid projectId, long seq, IConfiguration config, CurrentUser user, AppDbContext db,
            Infrastructure.Access.ProjectAccess access, OutboxSignal signal, TimeProvider clock) =>
        {
            if (!config.GetValue("Admin:Enabled", false)) throw ApiProblem.NotFound();
            var orgId = await db.Projects.Where(p => p.Id == projectId).Select(p => (Guid?)p.OrgId).SingleOrDefaultAsync() ?? throw ApiProblem.NotFound("Projeto");
            await access.RequireOrgAsync(user.Id, orgId, OrgRole.Owner);
            var updated = await db.ProjectEvents.Where(e => e.ProjectId == projectId && e.Seq == seq && e.Status == OutboxStatus.DeadLetter)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, OutboxStatus.Pending).SetProperty(e => e.Attempts, 0).SetProperty(e => e.NextAttemptAt, clock.GetUtcNow()));
            if (updated == 0) throw ApiProblem.NotFound("Evento em dead-letter");
            signal.Notify();
            return Results.NoContent();
        });
    }
}
