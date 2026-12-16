using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>SPEC-EVT §4: retry with backoff, per-project ordering, dead-letter and replay (AC-EVT-001..005).</summary>
[Collection(ApiCollection.Name)]
public sealed class OutboxTests(SyncoraFactory factory)
{
    [Fact]
    public async Task Transient_publish_failures_are_retried_and_order_is_preserved()
    {
        var ws = await Scenario.CreateAsync(factory);
        var hub = await ws.Owner.ConnectAsync();
        var baseline = (await hub.JoinAsync(ws.ProjectId)).GetProperty("currentSeq").GetInt64();

        factory.Faults.FailNext(ws.ProjectId, 3);
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "a");
        await ws.Owner.PatchAsync($"/api/tasks/{task["id"]}", new { baseVersion = 1, title = "b" });
        await ws.Owner.PatchAsync($"/api/tasks/{task["id"]}", new { baseVersion = 2, priority = "high" });

        await Wait.UntilAsync(() => hub.EventsOf(ws.ProjectId).Count() >= 3, "all three events delivered after retries");
        hub.EventsOf(ws.ProjectId).Select(e => e.GetProperty("seq").GetInt64()).ShouldBe([baseline + 1, baseline + 2, baseline + 3]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var first = await db.ProjectEvents.SingleAsync(e => e.ProjectId == ws.ProjectId && e.Seq == baseline + 1);
        first.Status.ShouldBe(OutboxStatus.Published);
        first.Attempts.ShouldBe(3);
    }

    [Fact]
    public async Task Permanent_failure_dead_letters_and_replay_delivers_it()
    {
        var ws = await Scenario.CreateAsync(factory);
        var hub = await ws.Owner.ConnectAsync();
        var baseline = (await hub.JoinAsync(ws.ProjectId)).GetProperty("currentSeq").GetInt64();
        var seq = baseline + 1;

        factory.Faults.FailAlways(ws.ProjectId);
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "envenenado");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await Wait.UntilAsync(async () => await db.ProjectEvents.AsNoTracking()
            .AnyAsync(e => e.ProjectId == ws.ProjectId && e.Seq == seq && e.Status == OutboxStatus.DeadLetter), "event dead-lettered");
        hub.EventsOf(ws.ProjectId).ShouldBeEmpty();

        // A dead-lettered event does not stall the project: the next event flows and the client sees the gap.
        factory.Faults.Clear(ws.ProjectId);
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "seguinte");
        await Wait.UntilAsync(() => hub.EventsOf(ws.ProjectId).Any(e => e.GetProperty("seq").GetInt64() == seq + 1), "next event delivered");

        await ws.Owner.PostAsync($"/api/admin/outbox/{ws.ProjectId}/{seq}/replay");
        await Wait.UntilAsync(() => hub.EventsOf(ws.ProjectId).Any(e => e.GetProperty("seq").GetInt64() == seq), "replayed event delivered");
    }

    [Fact]
    public async Task Event_waiting_in_backoff_is_never_overtaken_by_a_later_event_of_the_same_project()
    {
        var ws = await Scenario.CreateAsync(factory);
        var hub = await ws.Owner.ConnectAsync();
        var baseline = (await hub.JoinAsync(ws.ProjectId)).GetProperty("currentSeq").GetInt64();

        factory.Faults.FailNext(ws.ProjectId, 2);
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "primeiro");
        await Task.Delay(30); // let the first attempt fail and enter backoff
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "segundo");

        await Wait.UntilAsync(() => hub.EventsOf(ws.ProjectId).Count() >= 2, "both delivered");
        hub.EventsOf(ws.ProjectId).Select(e => e.GetProperty("seq").GetInt64()).ShouldBe([baseline + 1, baseline + 2]);
    }
}
