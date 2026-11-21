using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

public sealed class NodeCatalogTests : IDisposable
{
    private readonly PipelyApiFactory _factory = new();

    [Fact]
    public async Task Catalog_ListsAllBuiltInNodes_WithSchemas()
    {
        var ct = TestContext.Current.CancellationToken;
        using var viewer = await _factory.UserAsync(Role.Viewer);

        var catalog = (await viewer.GetFromJsonAsync<JsonElement[]>("/api/v1/nodes/catalog", ct))!;
        var types = catalog.Select(n => n.GetProperty("type").GetString()).Order().ToList();

        Assert.Equal(
            [
                "action.csv", "action.file", "action.http", "action.script",
                "logic.if", "logic.set",
                "notify.discord", "notify.email", "notify.slack", "notify.webhook",
                "trigger.cron", "trigger.folder", "trigger.manual", "trigger.webhook",
            ],
            types);

        var ifNode = catalog.Single(n => n.GetProperty("type").GetString() == "logic.if");
        Assert.Equal(["true", "false"], ifNode.GetProperty("outputs").EnumerateArray().Select(o => o.GetString()));
        Assert.Equal("object", ifNode.GetProperty("parametersSchema").GetProperty("type").GetString());
        Assert.All(catalog, n => Assert.Equal(n.GetProperty("type").GetString()!.StartsWith("trigger.", StringComparison.Ordinal), n.GetProperty("isTrigger").GetBoolean()));
    }

    [Fact]
    public async Task Publish_WithUnknownNodeType_Returns400OnThatNode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var created = await editor.PostAsJsonAsync("/api/v1/flows", new { name = "f" }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new[]
            {
                new { id = "t", type = "trigger.manual", name = "T", typeVersion = 1, position = new { x = 0, y = 0 } },
                new { id = "p", type = "plugin.gone", name = "P", typeVersion = 1, position = new { x = 1, y = 0 } },
            },
            edges = new[] { new { from = "t", fromPort = "main", to = "p", toPort = "main" } },
        };
        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "f", definition }, ct);

        var response = await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("plugin.gone", problem.GetProperty("errors").GetProperty("p")[0].GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_WithInvalidCron_Returns400OnTheTrigger()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var created = await editor.PostAsJsonAsync("/api/v1/flows", new { name = "cron" }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new[] { new { id = "c", type = "trigger.cron", name = "C", typeVersion = 1, position = new { x = 0, y = 0 }, parameters = new { cron = "every day" } } },
            edges = Array.Empty<object>(),
        };
        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "cron", definition }, ct);

        var response = await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(problem.GetProperty("errors").TryGetProperty("c", out _));
    }

    public void Dispose() => _factory.Dispose();
}
