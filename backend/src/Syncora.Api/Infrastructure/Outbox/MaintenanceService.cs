using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Syncora.Api.Infrastructure.Persistence;

namespace Syncora.Api.Infrastructure.Outbox;

/// <summary>Retention jobs (SPEC-DATA §5): published events 30 d, idempotency keys 24 h, notifications 90/180 d.</summary>
public sealed class MaintenanceService(IServiceScopeFactory scopes, IOptions<OutboxOptions> options, TimeProvider clock, ILogger<MaintenanceService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
        do
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Maintenance failed"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = clock.GetUtcNow();
        var eventsCutoff = now - options.Value.Retention;
        await db.ProjectEvents.Where(e => e.Status == OutboxStatus.Published && e.OccurredAt < eventsCutoff).ExecuteDeleteAsync(ct);
        var idemCutoff = now.AddHours(-24);
        await db.IdempotencyKeys.Where(k => k.CreatedAt < idemCutoff).ExecuteDeleteAsync(ct);
        var readCutoff = now.AddDays(-90);
        var unreadCutoff = now.AddDays(-180);
        await db.Notifications.Where(n => (n.ReadAt != null && n.ReadAt < readCutoff) || n.CreatedAt < unreadCutoff).ExecuteDeleteAsync(ct);
    }
}
