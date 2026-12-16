using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Syncora.Api.Infrastructure.Observability;
using Syncora.Api.Infrastructure.Persistence;

namespace Syncora.Api.Infrastructure.Outbox;

/// <summary>
/// Publishes pending project events in (project, seq) order with retry, exponential backoff and dead-lettering
/// (ADR-008, SPEC-EVT §1). A failure blocks later events of the same project in that cycle to preserve order.
/// </summary>
public sealed class OutboxDispatcher(
    IServiceScopeFactory scopes,
    OutboxSignal signal,
    IOptions<OutboxOptions> options,
    TimeProvider clock,
    Telemetry telemetry,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    public DateTimeOffset LastHeartbeat { get; private set; } = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            LastHeartbeat = clock.GetUtcNow();
            try
            {
                var processed = await DispatchOnceAsync(stoppingToken);
                if (processed >= options.Value.BatchSize) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox dispatch cycle failed");
            }

            try { await signal.WaitAsync(options.Value.PollInterval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    public async Task<int> DispatchOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var opts = options.Value;
        var now = clock.GetUtcNow();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.ProjectEvents
            .FromSqlInterpolated($"""
                SELECT e.* FROM project_events e
                WHERE e.status = 'pending' AND e.next_attempt_at <= {now}
                  -- Per-project order: never overtake an earlier event that is still pending (e.g. in backoff).
                  -- Dead-lettered events do not block; clients see the seq gap and recover via catch-up.
                  AND NOT EXISTS (SELECT 1 FROM project_events p WHERE p.project_id = e.project_id AND p.seq < e.seq AND p.status = 'pending')
                ORDER BY e.project_id, e.seq
                LIMIT {opts.BatchSize}
                FOR UPDATE OF e SKIP LOCKED
                """)
            .ToListAsync(ct);
        if (batch.Count == 0) return 0;

        var eventIds = batch.Select(e => e.EventId).ToList();
        var notifications = await db.Notifications.AsNoTracking().Where(n => eventIds.Contains(n.EventId)).ToListAsync(ct);
        var blocked = new HashSet<Guid>();

        foreach (var evt in batch)
        {
            if (blocked.Contains(evt.ProjectId)) continue;
            using var activity = Telemetry.Source.StartActivity("outbox.dispatch", ActivityKind.Producer, parentContext: default,
                links: ActivityContext.TryParse(evt.CorrelationId, null, out var parent) ? [new ActivityLink(parent)] : null);
            activity?.SetTag("syncora.event_id", evt.EventId);
            activity?.SetTag("syncora.project_id", evt.ProjectId);
            activity?.SetTag("syncora.seq", evt.Seq);
            try
            {
                var targets = notifications.Where(n => n.EventId == evt.EventId).Select(n => (n.UserId, NotificationDto.From(n))).ToList();
                await publisher.PublishAsync(EventEnvelope.From(evt), targets, ct);
                evt.Status = OutboxStatus.Published;
                evt.PublishedAt = clock.GetUtcNow();
                evt.LastError = null;
                telemetry.OutboxPublished.Add(1);
                telemetry.OutboxLag.Record((evt.PublishedAt.Value - evt.OccurredAt).TotalMilliseconds);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                blocked.Add(evt.ProjectId);
                evt.Attempts++;
                evt.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                telemetry.OutboxFailures.Add(1);
                if (evt.Attempts >= opts.MaxAttempts)
                {
                    evt.Status = OutboxStatus.DeadLetter;
                    telemetry.OutboxDeadLetters.Add(1);
                    logger.LogError(ex, "Event {EventId} (project {ProjectId}, seq {Seq}) dead-lettered after {Attempts} attempts",
                        evt.EventId, evt.ProjectId, evt.Seq, evt.Attempts);
                }
                else
                {
                    evt.NextAttemptAt = clock.GetUtcNow() + Backoff(evt.Attempts, opts);
                    logger.LogWarning("Publishing event {EventId} failed (attempt {Attempts}); retrying at {Next}", evt.EventId, evt.Attempts, evt.NextAttemptAt);
                }
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return batch.Count;
    }

    public static TimeSpan Backoff(int attempts, OutboxOptions opts)
    {
        var seconds = Math.Min(opts.BaseBackoff.TotalSeconds * Math.Pow(2, attempts - 1), opts.MaxBackoff.TotalSeconds);
        return TimeSpan.FromSeconds(seconds * (0.8 + Random.Shared.NextDouble() * 0.4));
    }
}
