using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pipely.Api.Tests.EndToEnd;
using Pipely.Domain.Users;

namespace Pipely.Api.Tests;

/// <summary>Execution endpoints without a broker.</summary>
public sealed class ExecutionApiTests : IDisposable
{
    private readonly PipelyApiFactory _factory = new();

    [Fact]
    public async Task Run_WhenQueueIsDown_Returns503_AndRecordsFailure()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        var flowId = await PipelyStack.PublishManualFlowAsync(editor, ct);

        var run = await editor.PostAsync($"/api/v1/flows/{flowId}/run", null, ct);
        var page = await editor.GetFromJsonAsync<JsonElement>($"/api/v1/executions?flowId={flowId}", ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, run.StatusCode);
        var execution = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("Failed", execution.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Run_UnpublishedFlow_Returns409_AndViewerCannotRun()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _factory.UserAsync(Role.Editor);
        using var viewer = await _factory.UserAsync(Role.Viewer);
        var created = await editor.PostAsJsonAsync("/api/v1/flows", new { name = "draft" }, ct);
        var flowId = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();

        var unpublished = await editor.PostAsync($"/api/v1/flows/{flowId}/run", null, ct);
        var forbidden = await viewer.PostAsync($"/api/v1/flows/{flowId}/run", null, ct);
        var missing = await viewer.GetAsync($"/api/v1/executions/{Guid.NewGuid()}", ct);

        Assert.Equal(HttpStatusCode.Conflict, unpublished.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    public void Dispose() => _factory.Dispose();
}
