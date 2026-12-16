using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>SPEC-CONC: field-group conflicts (B-02), strict move conflicts (Q1), gap-free seq and idempotency.</summary>
[Collection(ApiCollection.Name)]
public sealed class ConcurrencyTests(SyncoraFactory factory)
{
    [Fact]
    public async Task Edits_to_different_fields_from_the_same_base_both_succeed()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);
        var url = $"/api/tasks/{task["id"]}";

        await ws.Owner.PatchAsync(url, new { baseVersion = 1, title = "Novo título" });
        var res = await bob.PatchAsync(url, new { baseVersion = 1, priority = "high" });

        res["data"]!["title"]!.GetValue<string>().ShouldBe("Novo título");
        res["data"]!["priority"]!.GetValue<string>().ShouldBe("high");
        res["data"]!["version"]!.GetValue<long>().ShouldBe(3);
    }

    [Fact]
    public async Task Edits_to_the_same_field_from_a_stale_base_conflict_with_details()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);
        var url = $"/api/tasks/{task["id"]}";

        await ws.Owner.PatchAsync(url, new { baseVersion = 1, title = "Do Ana" });
        var conflict = await bob.PatchAsync(url, new { baseVersion = 1, title = "Do Bob" }, HttpStatusCode.Conflict);

        conflict["code"]!.GetValue<string>().ShouldBe("VERSION_CONFLICT");
        conflict["conflictingFields"]!.AsArray().Select(f => f!.GetValue<string>()).ShouldBe(["title"]);
        conflict["current"]!["title"]!.GetValue<string>().ShouldBe("Do Ana");
        conflict["lastModifiedBy"]!["displayName"]!.GetValue<string>().ShouldBe("Ana");
        // The rejected change was not persisted (UX rule: never show a rejected change as saved).
        (await bob.GetAsync(url))["title"]!.GetValue<string>().ShouldBe("Do Ana");
    }

    [Fact]
    public async Task Concurrent_moves_of_the_same_task_one_wins_the_other_gets_409()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);
        var url = $"/api/tasks/{task["id"]}/move";

        var results = await Task.WhenAll(
            ws.Owner.SendAsync(HttpMethod.Post, url, new { baseVersion = 1, toColumnId = ws.Columns[1] }),
            bob.SendAsync(HttpMethod.Post, url, new { baseVersion = 1, toColumnId = ws.Columns[2] }));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        results.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
    }

    [Fact]
    public async Task Parallel_writes_produce_a_gap_free_sequence_and_distinct_ranks()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var startSeq = (await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/events?afterSeq=0"))["currentSeq"]!.GetValue<long>();

        var creates = Enumerable.Range(0, 20).Select(i =>
            (i % 2 == 0 ? ws.Owner : bob).SendAsync(HttpMethod.Post, $"/api/columns/{ws.Columns[0]}/tasks", new { title = $"T{i}" }));
        (await Task.WhenAll(creates)).ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created);

        var events = (await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/events?afterSeq={startSeq}&limit=100"))["events"]!.AsArray();
        events.Select(e => e!["seq"]!.GetValue<long>()).ShouldBe(Enumerable.Range((int)startSeq + 1, 20).Select(i => (long)i));

        var snapshot = await ws.Owner.GetAsync($"/api/boards/{ws.BoardId}");
        var tasks = snapshot["tasks"]!.AsArray();
        tasks.Count.ShouldBe(20);
        tasks.Select(t => t!["rank"]!.GetValue<string>()).Distinct().Count().ShouldBe(20);
        tasks.Select(t => t!["number"]!.GetValue<long>()).Distinct().Count().ShouldBe(20);
    }

    [Fact]
    public async Task Same_idempotency_key_sent_twice_in_parallel_creates_one_task()
    {
        var ws = await Scenario.CreateAsync(factory);
        var key = Guid.NewGuid().ToString();
        var url = $"/api/columns/{ws.Columns[0]}/tasks";

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            ws.Owner.SendAsync(HttpMethod.Post, url, new { title = "Uma só" }, idempotencyKey: key)));
        results.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created);
        var ids = await Task.WhenAll(results.Select(async r => System.Text.Json.Nodes.JsonNode.Parse(await r.Content.ReadAsStringAsync())!["data"]!["id"]!.GetValue<Guid>()));
        ids.Distinct().Count().ShouldBe(1);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Tasks.CountAsync(t => t.ProjectId == ws.ProjectId)).ShouldBe(1);
        (await db.ProjectEvents.CountAsync(e => e.ProjectId == ws.ProjectId && e.Type == "TaskCreated")).ShouldBe(1);

        var reused = await ws.Owner.PostAsync(url, new { title = "Outro conteúdo" }, HttpStatusCode.UnprocessableEntity, key);
        reused["code"]!.GetValue<string>().ShouldBe("IDEMPOTENCY_KEY_REUSED");
    }

    [Fact]
    public async Task Moving_into_a_done_column_sets_completedAt_and_moving_out_clears_it()
    {
        var ws = await Scenario.CreateAsync(factory);
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);
        var moved = await ws.Owner.PostAsync($"/api/tasks/{task["id"]}/move", new { baseVersion = 1, toColumnId = ws.Columns[2] });
        moved["data"]!["completedAt"].ShouldNotBeNull();
        var back = await ws.Owner.PostAsync($"/api/tasks/{task["id"]}/move", new { baseVersion = 2, toColumnId = ws.Columns[0] });
        back["data"]!["completedAt"].ShouldBeNull();
    }

    [Fact]
    public async Task Repeated_inserts_after_the_same_anchor_keep_order_and_trigger_rebalance()
    {
        var ws = await Scenario.CreateAsync(factory);
        var first = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "first");
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "last");
        var firstId = first["id"]!.GetValue<Guid>();
        // ~6 inserts per extra base62 digit → the 32-char threshold is crossed after ~200 inserts.
        var n = 0;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        async Task<bool> Rebalanced() => await db.ProjectEvents.AnyAsync(e => e.ProjectId == ws.ProjectId && e.Type == "ColumnTasksRebalanced");
        for (var i = 0; i < 400 && (i % 10 != 0 || !await Rebalanced()); i++, n++)
        {
            var t = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[1], $"t{i}");
            await ws.Owner.PostAsync($"/api/tasks/{t["id"]}/move", new { baseVersion = 1, toColumnId = ws.Columns[0], afterTaskId = firstId });
        }
        (await Rebalanced()).ShouldBeTrue();

        var titles = (await ws.Owner.GetAsync($"/api/boards/{ws.BoardId}"))["tasks"]!.AsArray()
            .Where(t => t!["columnId"]!.GetValue<Guid>() == ws.Columns[0])
            .OrderBy(t => t!["rank"]!.GetValue<string>(), StringComparer.Ordinal).Select(t => t!["title"]!.GetValue<string>()).ToList();
        List<string> expected = ["first", .. Enumerable.Range(0, n).Reverse().Select(i => $"t{i}"), "last"];
        titles.ShouldBe(expected);

    }
}
