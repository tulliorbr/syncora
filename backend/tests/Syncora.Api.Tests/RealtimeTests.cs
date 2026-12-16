using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Shouldly;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>SPEC-RT: group authorization, live fan-out, catch-up after disconnect, presence and access revocation.</summary>
[Collection(ApiCollection.Name)]
public sealed class RealtimeTests(SyncoraFactory factory)
{
    [Fact]
    public async Task Outsider_cannot_join_a_project_group()
    {
        var ws = await Scenario.CreateAsync(factory);
        var outsider = await factory.NewUser().SignupAsync();
        var hub = await outsider.ConnectAsync();
        var ex = await Should.ThrowAsync<HubException>(() => hub.JoinAsync(ws.ProjectId));
        ex.Message.ShouldContain("forbidden");
    }

    [Fact]
    public async Task Change_by_one_user_reaches_the_other_once_with_the_full_dto()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var bobHub = await bob.ConnectAsync();
        var join = await bobHub.JoinAsync(ws.ProjectId);
        var baseline = join.GetProperty("currentSeq").GetInt64();

        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Ao vivo");

        await Wait.UntilAsync(() => bobHub.EventsOf(ws.ProjectId).Any(), "Bob receives TaskCreated");
        var evt = bobHub.EventsOf(ws.ProjectId).Single();
        evt.GetProperty("type").GetString().ShouldBe("TaskCreated");
        evt.GetProperty("seq").GetInt64().ShouldBe(baseline + 1);
        evt.GetProperty("payload").GetProperty("task").GetProperty("title").GetString().ShouldBe("Ao vivo");
        evt.GetProperty("actor").GetProperty("userId").GetGuid().ShouldBe(ws.Owner.Id);
        evt.GetProperty("payload").GetProperty("task").GetProperty("id").GetGuid().ShouldBe(task["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Events_of_another_project_are_never_delivered()
    {
        var a = await Scenario.CreateAsync(factory, "Alpha");
        var b = await Scenario.CreateAsync(factory, "Beta");
        var hubA = await a.Owner.ConnectAsync();
        await hubA.JoinAsync(a.ProjectId);

        await Scenario.CreateTaskAsync(b.Owner, b.Columns[0], "segredo");
        await Scenario.CreateTaskAsync(a.Owner, a.Columns[0], "visível");

        await Wait.UntilAsync(() => !hubA.Events.IsEmpty, "A receives its own event");
        await Task.Delay(300);
        hubA.Events.ShouldAllBe(e => e.GetProperty("projectId").GetGuid() == a.ProjectId);
    }

    [Fact]
    public async Task Client_that_was_offline_recovers_missed_events_in_order_via_catch_up()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var hub = await bob.ConnectAsync();
        var lastSeq = (await hub.JoinAsync(ws.ProjectId)).GetProperty("currentSeq").GetInt64();
        await hub.Connection.StopAsync(); // Bob goes offline

        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "offline 1");
        await ws.Owner.PatchAsync($"/api/tasks/{task["id"]}", new { baseVersion = 1, title = "offline 2" });
        await ws.Owner.PostAsync($"/api/tasks/{task["id"]}/move", new { baseVersion = 2, toColumnId = ws.Columns[1] });

        await hub.Connection.StartAsync();
        var current = (await hub.JoinAsync(ws.ProjectId)).GetProperty("currentSeq").GetInt64();
        current.ShouldBe(lastSeq + 3);

        var missed = await bob.GetAsync($"/api/projects/{ws.ProjectId}/events?afterSeq={lastSeq}");
        missed["events"]!.AsArray().Select(e => e!["type"]!.GetValue<string>()).ShouldBe(["TaskCreated", "TaskUpdated", "TaskMoved"]);
        missed["events"]!.AsArray().Select(e => e!["seq"]!.GetValue<long>()).ShouldBe([lastSeq + 1, lastSeq + 2, lastSeq + 3]);
    }

    [Fact]
    public async Task Catch_up_beyond_retention_returns_410()
    {
        var ws = await Scenario.CreateAsync(factory);
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);
        await using (var conn = new Npgsql.NpgsqlConnection(factory.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand("DELETE FROM project_events WHERE project_id = @p AND seq = 1", conn);
            cmd.Parameters.AddWithValue("p", ws.ProjectId);
            await cmd.ExecuteNonQueryAsync();
        }
        var res = await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/events?afterSeq=0", HttpStatusCode.Gone);
        res["code"]!.GetValue<string>().ShouldBe("EVENTS_EXPIRED");
    }

    [Fact]
    public async Task Presence_lists_each_user_once_even_with_multiple_tabs()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var anaHub = await ws.Owner.ConnectAsync();
        await anaHub.JoinAsync(ws.ProjectId);
        var bobTab1 = await bob.ConnectAsync();
        var bobTab2 = await bob.ConnectAsync();
        await bobTab1.JoinAsync(ws.ProjectId);
        var join = await bobTab2.JoinAsync(ws.ProjectId);

        var users = join.GetProperty("presence").EnumerateArray().Select(u => u.GetProperty("userId").GetGuid()).ToList();
        users.Count.ShouldBe(2);
        users.ShouldBe([ws.Owner.Id, bob.Id], ignoreOrder: true);

        await Wait.UntilAsync(() => anaHub.Presence.Any(p => Ids(p).Contains(bob.Id)), "Ana sees Bob online");
    }

    [Fact]
    public async Task Removed_member_gets_accessRevoked_and_stops_receiving_events()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var hub = await bob.ConnectAsync();
        await hub.JoinAsync(ws.ProjectId);

        await ws.Owner.DeleteAsync($"/api/projects/{ws.ProjectId}/members/{bob.Id}");
        await Wait.UntilAsync(() => !hub.Revocations.IsEmpty, "Bob is told his access was revoked");
        var before = hub.EventsOf(ws.ProjectId).Count();

        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "depois da remoção");
        await Task.Delay(500);
        hub.EventsOf(ws.ProjectId).Count().ShouldBe(before);
        await bob.GetAsync($"/api/boards/{ws.BoardId}", HttpStatusCode.NotFound);
        await Should.ThrowAsync<HubException>(() => hub.JoinAsync(ws.ProjectId));
    }

    [Fact]
    public async Task Mention_creates_a_live_notification_for_the_mentioned_user_only()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var carol = await Scenario.AddMemberAsync(factory, ws, "Editor", "Carol");
        var bobHub = await bob.ConnectAsync();
        var carolHub = await carol.ConnectAsync();
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);

        await ws.Owner.PostAsync($"/api/tasks/{task["id"]}/comments", new { body = $"Olha isso @[Bob]({bob.Id})" }, HttpStatusCode.Created);

        await Wait.UntilAsync(() => !bobHub.Notifications.IsEmpty, "Bob gets the mention");
        var n = bobHub.Notifications.Single();
        n.GetProperty("type").GetString().ShouldBe("Mentioned");
        (await bob.GetAsync("/api/notifications/unread-count"))["count"]!.GetValue<int>().ShouldBe(1);
        (await carol.GetAsync("/api/notifications/unread-count"))["count"]!.GetValue<int>().ShouldBe(0);
        carolHub.Notifications.ShouldBeEmpty();
    }

    private static List<Guid> Ids(JsonElement presence) =>
        presence.GetProperty("users").EnumerateArray().Select(u => u.GetProperty("userId").GetGuid()).ToList();
}
