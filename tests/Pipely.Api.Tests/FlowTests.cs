using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

public sealed class FlowTests : IDisposable
{
    private readonly PipelyApiFactory _factory = new();

    private static object ValidDefinition(string marker) => new
    {
        nodes = new object[]
        {
            new { id = "t", type = "trigger.manual", name = "Start", typeVersion = 1, position = new { x = 0, y = 0 } },
            new { id = "a", type = "action.http", name = marker, typeVersion = 1, position = new { x = 200, y = 0 }, parameters = (object)new { url = "https://example.test" } },
        },
        edges = new[] { new { from = "t", fromPort = "main", to = "a", toPort = "main" } },
    };

    [Fact]
    public async Task Publish_RejectsMissingRequiredParameters_AndUnknownNodeReferences()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var id = await CreateAsync(editor, ct);
        var definition = new
        {
            nodes = new object[]
            {
                new { id = "t", type = "trigger.manual", name = "Start", typeVersion = 1, position = new { x = 0, y = 0 } },
                new { id = "http", type = "action.http", name = "Fetch", typeVersion = 1, position = new { x = 200, y = 0 } },
                new { id = "set", type = "logic.set", name = "Map", typeVersion = 1, position = new { x = 400, y = 0 }, parameters = new { fields = new[] { new { name = "x", value = "{{ $node['nope'].json.a }}" } } } },
            },
            edges = new[]
            {
                new { from = "t", fromPort = "main", to = "http", toPort = "main" },
                new { from = "http", fromPort = "main", to = "set", toPort = "main" },
            },
        };
        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "f", definition }, ct);

        var response = await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("errors");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("'URL' is required.", errors.GetProperty("http")[0].GetString());
        Assert.Contains("$node['nope']", errors.GetProperty("set")[0].GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Viewer_CanReadButNotWrite()
    {
        var ct = TestContext.Current.CancellationToken;
        using var viewer = await _factory.UserAsync(Role.Viewer);

        var list = await viewer.GetAsync("/api/v1/flows", ct);
        var create = await viewer.PostAsJsonAsync("/api/v1/flows", new { name = "nope" }, ct);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Publish_InvalidFlow_Returns400KeyedByNode()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var id = await CreateAsync(editor, ct);
        var noTrigger = new
        {
            nodes = new[] { new { id = "a", type = "action.http", name = "A", typeVersion = 1, position = new { x = 0, y = 0 } } },
            edges = new[] { new { from = "a", fromPort = "main", to = "ghost", toPort = "main" } },
        };
        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "f", definition = noTrigger }, ct);

        var response = await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(problem.GetProperty("errors").TryGetProperty("ghost", out _));
        Assert.True(problem.GetProperty("errors").TryGetProperty("flow", out _));
    }

    [Fact]
    public async Task Publish_CreatesImmutableVersions_AndActivateRequiresOne()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var id = await CreateAsync(editor, ct);

        var early = await editor.PostAsync($"/api/v1/flows/{id}/activate", null, ct);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "f", definition = ValidDefinition("v1") }, ct);
        (await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct)).EnsureSuccessStatusCode();
        await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "f", definition = ValidDefinition("v2") }, ct);
        (await editor.PostAsync($"/api/v1/flows/{id}/publish", null, ct)).EnsureSuccessStatusCode();
        var activated = await editor.PostAsync($"/api/v1/flows/{id}/activate", null, ct);

        var versions = await editor.GetFromJsonAsync<JsonElement[]>($"/api/v1/flows/{id}/versions", ct);
        var detail = await activated.Content.ReadFromJsonAsync<JsonElement>(ct);

        Assert.Equal([2, 1], versions!.Select(v => v.GetProperty("number").GetInt32()));
        Assert.True(detail.GetProperty("isActive").GetBoolean());
        Assert.Equal(versions![0].GetProperty("id").GetGuid(), detail.GetProperty("currentVersionId").GetGuid());
    }

    [Fact]
    public async Task Update_MalformedDefinition_Returns400_AndUnknownFlow404()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var id = await CreateAsync(editor, ct);

        var malformed = await editor.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "f", definition = new { nodes = 3 } }, ct);
        var missing = await editor.GetAsync($"/api/v1/flows/{Guid.NewGuid()}", ct);

        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static async Task<Guid> CreateAsync(HttpClient client, CancellationToken ct)
    {
        var response = await client.PostAsJsonAsync("/api/v1/flows", new { name = "Inbox", tags = new[] { "files" } }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
    }

    public void Dispose() => _factory.Dispose();
}
