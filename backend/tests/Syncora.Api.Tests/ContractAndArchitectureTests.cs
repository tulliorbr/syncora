using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using NetArchTest.Rules;
using Shouldly;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>SPEC-RT §contract: every emitted event validates against specs/10-realtime-protocol/contracts/events.v1.schema.json.</summary>
[Collection(ApiCollection.Name)]
public sealed class EventContractTests(SyncoraFactory factory)
{
    private static readonly Lazy<JsonSchema> Schema = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "specs"))) dir = dir.Parent;
        dir.ShouldNotBeNull("repository root with specs/ not found");
        return JsonSchema.FromFile(Path.Combine(dir.FullName, "specs", "10-realtime-protocol", "contracts", "events.v1.schema.json"));
    });

    [Fact]
    public async Task All_events_from_a_realistic_session_match_the_published_schema()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var task = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Contrato");
        var id = task["id"]!.GetValue<Guid>();
        await ws.Owner.PatchAsync($"/api/tasks/{id}", new { baseVersion = 1, title = "Contrato v2", dueDate = "2027-01-10" });
        await ws.Owner.PostAsync($"/api/tasks/{id}/move", new { baseVersion = 2, toColumnId = ws.Columns[1] });
        await ws.Owner.PutAsync($"/api/tasks/{id}/assignees/{bob.Id}");
        var label = await ws.Owner.PostAsync($"/api/projects/{ws.ProjectId}/labels", new { name = "bug", color = "#ef4444" }, System.Net.HttpStatusCode.Created);
        await ws.Owner.PutAsync($"/api/tasks/{id}/labels/{label["data"]!["id"]}");
        var comment = await bob.PostAsync($"/api/tasks/{id}/comments", new { body = $"ok @[Ana]({ws.Owner.Id})" }, System.Net.HttpStatusCode.Created);
        await bob.DeleteAsync($"/api/comments/{comment["data"]!["id"]}");
        await ws.Owner.PostAsync($"/api/boards/{ws.BoardId}/columns", new { name = "QA" }, System.Net.HttpStatusCode.Created);
        await ws.Owner.PostAsync($"/api/tasks/{id}/archive");
        await ws.Owner.PostAsync($"/api/tasks/{id}/restore");
        await ws.Owner.PatchAsync($"/api/projects/{ws.ProjectId}/members/{bob.Id}", new { role = "Viewer" });

        var events = (await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/events?afterSeq=0"))["events"]!.AsArray();
        events.Count.ShouldBeGreaterThan(10);
        foreach (var evt in events)
        {
            var result = Schema.Value.Evaluate(JsonDocument.Parse(evt!.ToJsonString()).RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
            result.IsValid.ShouldBeTrue($"{evt["type"]} violates the schema: {Errors(result)}");
        }
    }

    private static string Errors(EvaluationResults r) =>
        string.Join("; ", (r.Details ?? []).Where(d => d.Errors is not null).SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")).Take(5));
}

/// <summary>ADR-002: the domain is framework-free; modules do not reach into each other's internals.</summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void Domain_does_not_depend_on_aspnet_ef_or_the_api()
    {
        var result = Types.InAssembly(typeof(Syncora.Domain.Rank).Assembly).ShouldNot()
            .HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql", "Syncora.Api")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypes?.Select(t => t.FullName) ?? []));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_feature_modules()
    {
        var result = Types.InAssembly(typeof(Program).Assembly).That().ResideInNamespace("Syncora.Api.Infrastructure")
            .ShouldNot().HaveDependencyOnAny("Syncora.Api.Modules")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypes?.Select(t => t.FullName) ?? []));
    }

    [Fact]
    public void Endpoint_modules_do_not_use_the_hub_context_directly()
    {
        // Realtime delivery goes only through the outbox (ADR-005); modules never push to SignalR themselves.
        var result = Types.InAssembly(typeof(Program).Assembly).That().ResideInNamespace("Syncora.Api.Modules")
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore.SignalR")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(string.Join(", ", result.FailingTypes?.Select(t => t.FullName) ?? []));
    }
}
