using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Syncora.Api.Infrastructure.Persistence;
using Shouldly;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>NFR-SEC-005 (rate limiting cannot be bypassed) and NFR-SEC-007 (hub Origin check).</summary>
[Collection(ApiCollection.Name)]
public sealed class EdgeSecurityTests(SyncoraFactory factory)
{
    [Fact]
    public async Task Login_rate_limit_cannot_be_bypassed_by_spoofing_X_Forwarded_For()
    {
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:Enabled", "true"));
        using var client = limited.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await client.GetAsync("/api/auth/antiforgery")).EnsureSuccessStatusCode();
        // No XSRF header: requests are rejected anyway, but the limiter runs first and must still count them.
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { email = "nobody@test.dev", password = "wrong password!!", rememberMe = false }),
            };
            req.Headers.Add("X-Forwarded-For", $"203.0.113.{i + 1}"); // a different "client IP" every time
            statuses.Add((await client.SendAsync(req)).StatusCode);
        }
        statuses.ShouldContain(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Hub_negotiation_from_a_foreign_origin_is_rejected()
    {
        var user = await factory.NewUser().SignupAsync();
        var req = new HttpRequestMessage(HttpMethod.Post, "/hubs/collab/negotiate?negotiateVersion=1");
        req.Headers.Add("Origin", "https://evil.example");
        var res = await user.Http.SendAsync(req);
        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var same = new HttpRequestMessage(HttpMethod.Post, "/hubs/collab/negotiate?negotiateVersion=1");
        same.Headers.Add("Origin", "http://localhost");
        (await user.Http.SendAsync(same)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Invitation_links_are_never_written_to_logs_outside_development()
    {
        var ws = await Scenario.CreateAsync(factory);
        var res = await ws.Owner.PostAsync($"/api/orgs/{ws.OrgId}/invitations", new { email = "someone@test.dev", orgRole = "Member" }, HttpStatusCode.Created);
        var token = res["link"]!.GetValue<string>().Split("/invite/")[1];
        var id = res["invitation"]!["id"]!.GetValue<Guid>().ToString();

        await Wait.UntilAsync(() => factory.Logs.Messages.Any(m => m.Contains(id)), "invitation creation is logged");
        factory.Logs.Messages.ShouldNotContain(m => m.Contains(token) || m.Contains("/invite/"));
    }

    [Fact]
    public async Task Data_protection_keys_are_persisted_in_the_database()
    {
        await factory.NewUser().SignupAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.DataProtectionKeys.CountAsync()).ShouldBeGreaterThan(0);
    }
}
