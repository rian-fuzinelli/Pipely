using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Pipely.Application.Executions;
using Pipely.Domain.Executions;
using Pipely.Domain.Users;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Api.Tests.EndToEnd;

public sealed class ExecutionFlowTests(RabbitMqFixture rabbit) : IClassFixture<RabbitMqFixture>, IAsyncDisposable
{
    private readonly PipelyStack _stack = new(rabbit.ConnectionString);

    [Fact]
    public async Task Run_GoesThroughQueueAndWorker_AndStreamsProgress()
    {
        var ct = TestContext.Current.CancellationToken;
        await _stack.StartWorkerAsync(ct);
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var flowId = await PipelyStack.PublishManualFlowAsync(editor, ct);

        await using var hub = await _stack.ConnectHubAsync(Role.Viewer, ct);
        var finished = new TaskCompletionSource<ExecutionEvent>();
        hub.On<ExecutionEvent>("event", e =>
        {
            if (e is { Kind: ExecutionEventKind.Execution, Status: "Succeeded" })
            {
                finished.TrySetResult(e);
            }
        });
        await hub.InvokeAsync("WatchAll", ct);

        var run = await editor.PostAsJsonAsync($"/api/v1/flows/{flowId}/run", new { items = new[] { new { file = "a.csv" } } }, ct);
        Assert.Equal(HttpStatusCode.Accepted, run.StatusCode);
        var executionId = (await run.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();

        var detail = await PipelyStack.WaitForStatusAsync(editor, executionId, "Succeeded", ct);
        var pushed = await finished.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);

        Assert.Equal(executionId, pushed.ExecutionId);
        var output = detail.GetProperty("nodeRuns")[0].GetProperty("output").GetProperty("main")[0];
        Assert.Equal("a.csv", output.GetProperty("file").GetString());

        var page = await editor.GetFromJsonAsync<JsonElement>($"/api/v1/executions?flowId={flowId}&status=Succeeded", ct);
        Assert.Equal(1, page.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task OrphanedExecution_IsRecoveredWhenWorkerStarts()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var flowId = await PipelyStack.PublishManualFlowAsync(editor, ct);

        // Simulate the API saving an execution and dying before publishing it.
        Guid executionId;
        using (var scope = _stack.Api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();
            var flow = await db.Flows.FindAsync([flowId], ct);
            var execution = Execution.Queue(flowId, flow!.CurrentVersionId!.Value, TriggerKind.Manual, DateTimeOffset.UtcNow);
            db.Executions.Add(execution);
            await db.SaveChangesAsync(ct);
            executionId = execution.Id;
        }

        await _stack.StartWorkerAsync(ct);

        await PipelyStack.WaitForStatusAsync(editor, executionId, "Succeeded", ct);
    }

    [Fact]
    public async Task CancelQueued_And_RetryRules()
    {
        var ct = TestContext.Current.CancellationToken;
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var flowId = await PipelyStack.PublishManualFlowAsync(editor, ct);

        // No worker running: the execution stays queued until canceled.
        var run = await editor.PostAsync($"/api/v1/flows/{flowId}/run", null, ct);
        var executionId = (await run.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();

        var cancel = await editor.PostAsync($"/api/v1/executions/{executionId}/cancel", null, ct);
        var cancelAgain = await editor.PostAsync($"/api/v1/executions/{executionId}/cancel", null, ct);
        var retryCanceled = await editor.PostAsync($"/api/v1/executions/{executionId}/retry", null, ct);

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, cancelAgain.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, retryCanceled.StatusCode);

        await _stack.StartWorkerAsync(ct); // the stale message is dropped, status stays Canceled
        await Task.Delay(500, ct);
        await PipelyStack.WaitForStatusAsync(editor, executionId, "Canceled", ct);
    }

    public ValueTask DisposeAsync() => _stack.DisposeAsync();
}
