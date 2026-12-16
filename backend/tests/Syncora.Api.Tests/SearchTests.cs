using Shouldly;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>FR-SRCH-004..006: full-text search ignoring accents and case, prefix terms, key lookup and filters.</summary>
[Collection(ApiCollection.Name)]
public sealed class SearchTests(SyncoraFactory factory)
{
    private static List<string> Titles(System.Text.Json.Nodes.JsonNode page) =>
        page["items"]!.AsArray().Select(t => t!["title"]!.GetValue<string>()).ToList();

    [Fact]
    public async Task Text_search_ignores_accents_and_case_and_matches_prefixes()
    {
        var ws = await Scenario.CreateAsync(factory);
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Revisão da Configuração de Ações");
        await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Deploy em produção");

        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?q=revisao%20CONFIG")).ShouldBe(["Revisão da Configuração de Ações"]);
        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?q=acoes")).ShouldBe(["Revisão da Configuração de Ações"]);
        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?q=PRODUÇÃO")).ShouldBe(["Deploy em produção"]);
        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?q=inexistente")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Search_matches_description_and_task_key()
    {
        var ws = await Scenario.CreateAsync(factory);
        var a = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Primeira");
        await ws.Owner.PatchAsync($"/api/tasks/{a["id"]}", new { baseVersion = 1, description = "Integração com o gateway de pagamentos" });
        var b = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Segunda");

        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?q=integracao%20gateway")).ShouldBe(["Primeira"]);
        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?q={b["key"]}")).ShouldBe(["Segunda"]);
    }

    [Fact]
    public async Task Filters_by_assignee_priority_and_archived_state()
    {
        var ws = await Scenario.CreateAsync(factory);
        var bob = await Scenario.AddMemberAsync(factory, ws, "Editor", "Bob");
        var mine = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Minha urgente");
        await ws.Owner.PatchAsync($"/api/tasks/{mine["id"]}", new { baseVersion = 1, priority = "urgent" });
        await ws.Owner.PutAsync($"/api/tasks/{mine["id"]}/assignees/{ws.Owner.Id}");
        var bobs = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Do Bob");
        await ws.Owner.PutAsync($"/api/tasks/{bobs["id"]}/assignees/{bob.Id}");
        var old = await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], "Arquivada");
        await ws.Owner.PostAsync($"/api/tasks/{old["id"]}/archive");

        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?assignee=me")).ShouldBe(["Minha urgente"]);
        Titles(await bob.GetAsync($"/api/projects/{ws.ProjectId}/tasks?assignee=me")).ShouldBe(["Do Bob"]);
        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?priority=urgent,high")).ShouldBe(["Minha urgente"]);
        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks")).ShouldNotContain("Arquivada");
        Titles(await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?archived=only")).ShouldBe(["Arquivada"]);
    }

    [Fact]
    public async Task Results_are_paginated_with_an_opaque_cursor()
    {
        var ws = await Scenario.CreateAsync(factory);
        for (var i = 0; i < 5; i++) await Scenario.CreateTaskAsync(ws.Owner, ws.Columns[0], $"Item {i}");
        var first = await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?limit=3");
        Titles(first).Count.ShouldBe(3);
        var cursor = first["nextCursor"]!.GetValue<string>();
        var second = await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?limit=3&cursor={cursor}");
        Titles(second).Count.ShouldBe(2);
        second["nextCursor"].ShouldBeNull();
        Titles(first).Concat(Titles(second)).Distinct().Count().ShouldBe(5);
        await ws.Owner.GetAsync($"/api/projects/{ws.ProjectId}/tasks?cursor=garbage", System.Net.HttpStatusCode.BadRequest);
    }
}
