using System.Net;
using Shouldly;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>SPEC-AUTH permission matrix (AC-AUTH-*), project isolation (NFR-SEC-002) and CSRF/idempotency guards.</summary>
[Collection(ApiCollection.Name)]
public sealed class AuthorizationTests(SyncoraFactory factory)
{
    [Fact]
    public async Task Unauthenticated_requests_get_401()
    {
        var anon = factory.NewUser();
        await anon.EnsureXsrfAsync();
        (await anon.SendAsync(HttpMethod.Get, "/api/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anon.SendAsync(HttpMethod.Get, $"/api/projects/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Outsider_gets_404_for_every_resource_of_another_org()
    {
        var ws = await Scenario.CreateAsync(factory);
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);
        var taskId = task["id"]!.GetValue<Guid>();
        var outsider = await factory.NewUser().SignupAsync();

        await outsider.GetAsync($"/api/projects/{ws.ProjectId}", HttpStatusCode.NotFound);
        await outsider.GetAsync($"/api/boards/{ws.BoardId}", HttpStatusCode.NotFound);
        await outsider.GetAsync($"/api/tasks/{taskId}", HttpStatusCode.NotFound);
        await outsider.GetAsync($"/api/projects/{ws.ProjectId}/events?afterSeq=0", HttpStatusCode.NotFound);
        await outsider.PatchAsync($"/api/tasks/{taskId}", new { baseVersion = 1, title = "pwned" }, HttpStatusCode.NotFound);
        await outsider.PostAsync($"/api/columns/{ws.Columns[0]}/tasks", new { title = "x" }, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Viewer_can_read_but_not_write()
    {
        var ws = await Scenario.CreateAsync(factory);
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0]);
        var viewer = await Scenario.AddMemberAsync(factory, ws, "Viewer");

        await viewer.GetAsync($"/api/boards/{ws.BoardId}");
        await viewer.PostAsync($"/api/columns/{ws.Columns[0]}/tasks", new { title = "x" }, HttpStatusCode.Forbidden);
        await viewer.PatchAsync($"/api/tasks/{task["id"]}", new { baseVersion = 1, title = "x" }, HttpStatusCode.Forbidden);
        await viewer.PostAsync($"/api/tasks/{task["id"]}/comments", new { body = "oi" }, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Editor_cannot_manage_members_or_columns()
    {
        var ws = await Scenario.CreateAsync(factory);
        var editor = await Scenario.AddMemberAsync(factory, ws, "Editor");
        await Scenario.CreateTaskAsync(editor, ws.Columns[0]);
        await editor.PostAsync($"/api/boards/{ws.BoardId}/columns", new { name = "QA" }, HttpStatusCode.Forbidden);
        await editor.DeleteAsync($"/api/projects/{ws.ProjectId}/members/{ws.Owner.Id}", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Client_supplied_project_id_is_ignored_in_favour_of_the_resource_owner()
    {
        // A task id from project A cannot be moved into a column of project B, even by someone who administers both.
        var a = await Scenario.CreateAsync(factory, "Alpha");
        var other = await a.Owner.PostAsync($"/api/orgs/{a.OrgId}/projects", new { name = "Beta" }, HttpStatusCode.Created);
        var otherBoard = (await a.Owner.GetAsync($"/api/projects/{other["id"]}"))["boards"]![0]!["id"]!.GetValue<Guid>();
        var otherColumn = (await a.Owner.GetAsync($"/api/boards/{otherBoard}"))["columns"]![0]!["id"]!.GetValue<Guid>();
        var task = await Scenario.CreateTaskAsync(a.Owner, a.Columns[0]);

        var res = await a.Owner.PostAsync($"/api/tasks/{task["id"]}/move", new { baseVersion = 1, toColumnId = otherColumn }, HttpStatusCode.UnprocessableEntity);
        res["code"]!.GetValue<string>().ShouldBe("INVALID_POSITION");
    }

    [Fact]
    public async Task Mutations_without_xsrf_header_or_idempotency_key_are_rejected()
    {
        var ws = await Scenario.CreateAsync(factory);
        var noXsrf = new HttpRequestMessage(HttpMethod.Post, "/api/orgs") { Content = System.Net.Http.Json.JsonContent.Create(new { name = "x" }) };
        noXsrf.Headers.Add("X-XSRF-TOKEN", "forged");
        (await ws.Owner.Http.SendAsync(noXsrf)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var noKey = await ws.Owner.SendAsync(HttpMethod.Post, $"/api/columns/{ws.Columns[0]}/tasks", new { title = "x" }, withKey: false);
        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Oversized_and_invalid_payloads_are_rejected()
    {
        var ws = await Scenario.CreateAsync(factory);
        var res = await ws.Owner.PostAsync($"/api/columns/{ws.Columns[0]}/tasks", new { title = new string('a', 201) }, HttpStatusCode.UnprocessableEntity);
        res["errors"]!["title"].ShouldNotBeNull();
        await ws.Owner.PostAsync($"/api/columns/{ws.Columns[0]}/tasks", new { title = "ok", priority = "critical" }, HttpStatusCode.UnprocessableEntity);
    }
}
