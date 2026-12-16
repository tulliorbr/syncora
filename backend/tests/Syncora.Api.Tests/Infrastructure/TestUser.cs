using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Syncora.Api.Tests.Infrastructure;

/// <summary>
/// An independent API client (own cookie jar) that sends the antiforgery header and an Idempotency-Key automatically.
/// </summary>
public sealed class TestUser : IAsyncDisposable
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SyncoraFactory _factory;
    private readonly CookieContainer _cookies = new();
    private readonly List<HubClient> _hubs = [];

    public HttpClient Http { get; }
    public Guid Id { get; private set; }
    public string Email { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Password { get; } = "correct horse battery staple";

    public TestUser(SyncoraFactory factory)
    {
        _factory = factory;
        Http = new HttpClient(CreateHandler()) { BaseAddress = factory.Server.BaseAddress };
    }

    public HttpMessageHandler CreateHandler() => new SessionHandler(_cookies) { InnerHandler = _factory.Server.CreateHandler() };

    public async Task<TestUser> SignupAsync(string? name = null)
    {
        Name = name ?? "User " + Guid.NewGuid().ToString("N")[..6];
        Email = $"{Guid.NewGuid():N}@test.dev";
        await EnsureXsrfAsync();
        var me = await PostAsync("/api/auth/signup", new { displayName = Name, email = Email, password = Password }, HttpStatusCode.Created);
        Id = me["id"]!.GetValue<Guid>();
        return this;
    }

    public async Task EnsureXsrfAsync() => (await Http.GetAsync("/api/auth/antiforgery")).EnsureSuccessStatusCode();

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null, string? idempotencyKey = null, bool withKey = true)
    {
        var req = new HttpRequestMessage(method, url);
        if (body is not null) req.Content = JsonContent.Create(body, options: JsonOptions);
        if (withKey && method != HttpMethod.Get) req.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString());
        return Http.SendAsync(req);
    }

    public async Task<JsonNode> SendJsonAsync(HttpMethod method, string url, object? body = null, HttpStatusCode? expect = null, string? idempotencyKey = null)
    {
        var res = await SendAsync(method, url, body, idempotencyKey);
        var text = await res.Content.ReadAsStringAsync();
        if (expect is not null) res.StatusCode.ShouldBe(expect.Value, $"{method} {url} → {text}");
        else res.IsSuccessStatusCode.ShouldBeTrue($"{method} {url} → {(int)res.StatusCode} {text}");
        return string.IsNullOrEmpty(text) ? new JsonObject() : JsonNode.Parse(text)!;
    }

    public Task<JsonNode> GetAsync(string url, HttpStatusCode? expect = null) => SendJsonAsync(HttpMethod.Get, url, null, expect);
    public Task<JsonNode> PostAsync(string url, object? body = null, HttpStatusCode? expect = null, string? key = null) => SendJsonAsync(HttpMethod.Post, url, body ?? new { }, expect, key);
    public Task<JsonNode> PatchAsync(string url, object body, HttpStatusCode? expect = null) => SendJsonAsync(HttpMethod.Patch, url, body, expect);
    public Task<JsonNode> PutAsync(string url, HttpStatusCode? expect = null) => SendJsonAsync(HttpMethod.Put, url, null, expect);
    public Task<JsonNode> DeleteAsync(string url, HttpStatusCode? expect = null) => SendJsonAsync(HttpMethod.Delete, url, null, expect);

    public async Task<HubClient> ConnectAsync()
    {
        var hub = new HubClient(this, _factory);
        await hub.StartAsync();
        _hubs.Add(hub);
        return hub;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var h in _hubs) await h.DisposeAsync();
        Http.Dispose();
    }

    private sealed class SessionHandler(CookieContainer cookies) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!.IsAbsoluteUri ? request.RequestUri : new Uri(new Uri("http://localhost"), request.RequestUri);
            var header = cookies.GetCookieHeader(uri);
            if (!string.IsNullOrEmpty(header)) request.Headers.TryAddWithoutValidation("Cookie", header);
            var xsrf = cookies.GetCookies(uri)["XSRF-TOKEN"]?.Value;
            if (xsrf is not null && request.Method != HttpMethod.Get && !request.Headers.Contains("X-XSRF-TOKEN"))
                request.Headers.Add("X-XSRF-TOKEN", xsrf);
            var response = await base.SendAsync(request, ct);
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
                foreach (var c in setCookies) cookies.SetCookies(uri, c);
            return response;
        }
    }
}

/// <summary>A real SignalR client against the TestServer, recording every message it receives.</summary>
public sealed class HubClient(TestUser user, SyncoraFactory factory) : IAsyncDisposable
{
    public HubConnection Connection { get; private set; } = null!;
    public ConcurrentQueue<JsonElement> Events { get; } = new();
    public ConcurrentQueue<JsonElement> Presence { get; } = new();
    public ConcurrentQueue<JsonElement> Viewers { get; } = new();
    public ConcurrentQueue<JsonElement> Notifications { get; } = new();
    public ConcurrentQueue<JsonElement> Revocations { get; } = new();

    public async Task StartAsync()
    {
        Connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/collab"), o =>
            {
                o.Transports = HttpTransportType.LongPolling;
                o.HttpMessageHandlerFactory = _ => user.CreateHandler();
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions = TestUser.JsonOptions)
            .Build();
        Connection.On<JsonElement>("event", e => Events.Enqueue(e));
        Connection.On<JsonElement>("presence", e => Presence.Enqueue(e));
        Connection.On<JsonElement>("viewers", e => Viewers.Enqueue(e));
        Connection.On<JsonElement>("notification", e => Notifications.Enqueue(e));
        Connection.On<JsonElement>("accessRevoked", e => Revocations.Enqueue(e));
        await Connection.StartAsync();
    }

    public async Task<JsonElement> JoinAsync(Guid projectId) => await Connection.InvokeAsync<JsonElement>("JoinProject", projectId);

    public IEnumerable<JsonElement> EventsOf(Guid projectId) =>
        Events.Where(e => e.GetProperty("projectId").GetGuid() == projectId);

    public async ValueTask DisposeAsync()
    {
        if (Connection is not null) await Connection.DisposeAsync();
    }
}

public static class Wait
{
    /// <summary>Polls a condition instead of sleeping a fixed time (SPEC-TEST §2.3).</summary>
    public static async Task UntilAsync(Func<bool> condition, string because, int timeoutMs = 10_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Timed out waiting: {because}");
            await Task.Delay(25);
        }
    }

    public static async Task UntilAsync(Func<Task<bool>> condition, string because, int timeoutMs = 10_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Timed out waiting: {because}");
            await Task.Delay(25);
        }
    }
}

public static class Scenario
{
    public sealed record Workspace(TestUser Owner, Guid OrgId, Guid ProjectId, Guid BoardId, Guid[] Columns, string Key);

    /// <summary>Owner signs up, creates org + project; returns the default board columns (todo, in_progress, done).</summary>
    public static async Task<Workspace> CreateAsync(SyncoraFactory factory, string projectName = "Syncora")
    {
        var owner = await factory.NewUser().SignupAsync("Ana");
        var org = await owner.PostAsync("/api/orgs", new { name = "Acme " + Guid.NewGuid().ToString("N")[..4] }, HttpStatusCode.Created);
        var orgId = org["id"]!.GetValue<Guid>();
        var project = await owner.PostAsync($"/api/orgs/{orgId}/projects", new { name = projectName }, HttpStatusCode.Created);
        var projectId = project["id"]!.GetValue<Guid>();
        var details = await owner.GetAsync($"/api/projects/{projectId}");
        var boardId = details["boards"]![0]!["id"]!.GetValue<Guid>();
        var snapshot = await owner.GetAsync($"/api/boards/{boardId}");
        var columns = snapshot["columns"]!.AsArray().Select(c => c!["id"]!.GetValue<Guid>()).ToArray();
        return new Workspace(owner, orgId, projectId, boardId, columns, project["key"]!.GetValue<string>());
    }

    /// <summary>Signs up a new user and adds them to the org (via invitation acceptance) and project with the role.</summary>
    public static async Task<TestUser> AddMemberAsync(SyncoraFactory factory, Workspace ws, string role, string? name = null)
    {
        var user = await factory.NewUser().SignupAsync(name);
        var invite = await ws.Owner.PostAsync($"/api/orgs/{ws.OrgId}/invitations",
            new { email = user.Email, orgRole = "Member", projects = new[] { new { projectId = ws.ProjectId, role } } }, HttpStatusCode.Created);
        var token = invite["link"]!.GetValue<string>().Split("/invite/")[1];
        await user.PostAsync($"/api/invitations/{token}/accept");
        return user;
    }

    public static async Task<JsonNode> CreateTaskAsync(TestUser user, Guid columnId, string title = "Tarefa") =>
        (await user.PostAsync($"/api/columns/{columnId}/tasks", new { title }, HttpStatusCode.Created))["data"]!;

    public static T Service<T>(this SyncoraFactory f) where T : notnull => f.Services.GetRequiredService<T>();
}
