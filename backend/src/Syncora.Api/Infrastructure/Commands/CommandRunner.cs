using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Observability;
using Syncora.Api.Infrastructure.Outbox;
using Syncora.Api.Infrastructure.Persistence;

namespace Syncora.Api.Infrastructure.Commands;

public sealed record IdempotencyRequest(string Key, string RequestHash);

public sealed class IdempotentReplayException(IdempotencyRecord record) : Exception("Idempotent replay")
{
    public IdempotencyRecord Record { get; } = record;
}

/// <summary>Runs a command atomically: domain changes + events + activity + notifications + idempotency key (ADR-008/009/015).</summary>
public sealed class CommandRunner(
    AppDbContext db,
    ProjectAccess access,
    CurrentUser user,
    IHttpContextAccessor http,
    OutboxSignal signal,
    TimeProvider clock,
    Telemetry telemetry,
    IServiceProvider services,
    ILogger<CommandRunner> logger)
{
    public const string IdempotencyItemKey = "syncora.idempotency";

    public async Task<IResult> RunAsync<T>(string name, Func<CommandContext, Task<T>> body, int successStatus = StatusCodes.Status200OK, Actor? actor = null)
    {
        var result = await ExecuteAsync(name, body, successStatus, actor);
        return Results.Json(result, Json.Options, statusCode: successStatus);
    }

    public async Task<T> ExecuteAsync<T>(string name, Func<CommandContext, Task<T>> body, int successStatus = StatusCodes.Status200OK, Actor? actor = null)
    {
        using var activity = Telemetry.Source.StartActivity($"command.{name}");
        var started = Stopwatch.GetTimestamp();
        var outcome = "ok";
        var idem = http.HttpContext?.Items[IdempotencyItemKey] as IdempotencyRequest;
        actor ??= new Actor(user.Id, user.DisplayName);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var ctx = new CommandContext(db, access, actor, clock.GetUtcNow(), idem?.Key);
            var result = await body(ctx);
            if (idem is not null && actor.UserId is { } uid)
            {
                db.IdempotencyKeys.Add(new IdempotencyRecord
                {
                    UserId = uid,
                    Key = idem.Key,
                    RequestHash = idem.RequestHash,
                    StatusCode = successStatus,
                    ResponseBody = Json.Serialize(result),
                    CreatedAt = ctx.Now,
                });
            }
            try
            {
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (DbUpdateException ex) when (idem is not null && IsUniqueViolation(ex, "pk_idempotency_keys"))
            {
                // Same key raced with a concurrent request that committed first: replay its response.
                await tx.RollbackAsync();
                db.ChangeTracker.Clear();
                var stored = await db.IdempotencyKeys.AsNoTracking().SingleAsync(k => k.UserId == actor.UserId && k.Key == idem.Key);
                outcome = "replay";
                throw new IdempotentReplayException(stored);
            }
            catch (DbUpdateConcurrencyException)
            {
                outcome = "conflict";
                throw ApiProblem.Conflict("VERSION_CONFLICT", "O recurso foi alterado por outra pessoa.");
            }

            signal.Notify();
            foreach (var action in ctx.AfterCommitActions)
            {
                try { await action(services); }
                catch (Exception ex) { logger.LogWarning(ex, "After-commit action failed for {Command}", name); }
            }
            return result;
        }
        catch (ApiProblem p)
        {
            outcome = p.Status == 409 ? "conflict" : "rejected";
            if (p.Code == "VERSION_CONFLICT") telemetry.Conflicts.Add(1, new KeyValuePair<string, object?>("command", name));
            throw;
        }
        finally
        {
            telemetry.CommandDuration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object?>("command", name), new KeyValuePair<string, object?>("outcome", outcome));
        }
    }

    public static bool IsUniqueViolation(DbUpdateException ex, string? constraint = null) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
        && (constraint is null || pg.ConstraintName == constraint);
}
