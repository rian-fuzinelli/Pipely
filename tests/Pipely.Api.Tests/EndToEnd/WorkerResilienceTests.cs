using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Pipely.Domain.Users;
using RabbitMQ.Client;

namespace Pipely.Api.Tests.EndToEnd;

public sealed class WorkerResilienceTests(RabbitMqFixture rabbit) : IClassFixture<RabbitMqFixture>, IAsyncDisposable
{
    private readonly PipelyStack _stack = new(rabbit.ConnectionString);

    [Fact]
    public async Task MalformedMessages_AreDropped_AndDoNotBlockTheQueue()
    {
        var ct = TestContext.Current.CancellationToken;
        await _stack.StartWorkerAsync(ct); // MaxConcurrency = 2
        await PublishRawAsync("not json", "{\"executionId\":\"nope\"}", "[]");
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var flowId = await PipelyStack.PublishManualFlowAsync(editor, ct);

        var executionId = await RunAsync(editor, flowId, ct);

        await PipelyStack.WaitForStatusAsync(editor, executionId, "Succeeded", ct);
    }

    [Fact]
    public async Task ALongExecution_DoesNotHoldBackTheOthers()
    {
        var ct = TestContext.Current.CancellationToken;
        using var silentServer = new TcpListener(IPAddress.Loopback, 0); // accepts the connection and never answers
        silentServer.Start();
        await _stack.StartWorkerAsync(ct);
        using var editor = await _stack.Api.UserAsync(Role.Editor);
        var slowFlow = await PublishHttpFlowAsync(editor, $"http://127.0.0.1:{((IPEndPoint)silentServer.LocalEndpoint).Port}/", ct);
        var quickFlow = await PipelyStack.PublishManualFlowAsync(editor, ct);

        var slow = await RunAsync(editor, slowFlow, ct);
        await PipelyStack.WaitForStatusAsync(editor, slow, "Running", ct);
        var quick = await RunAsync(editor, quickFlow, ct);

        await PipelyStack.WaitForStatusAsync(editor, quick, "Succeeded", ct);
        await PipelyStack.WaitForStatusAsync(editor, slow, "Running", ct);
        (await editor.PostAsync($"/api/v1/executions/{slow}/cancel", null, ct)).EnsureSuccessStatusCode();
        await PipelyStack.WaitForStatusAsync(editor, slow, "Canceled", ct);
    }

    public ValueTask DisposeAsync() => _stack.DisposeAsync();

    private async Task PublishRawAsync(params string[] bodies)
    {
        var factory = new ConnectionFactory { Uri = new Uri(rabbit.ConnectionString) };
        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        foreach (var body in bodies)
        {
            await channel.BasicPublishAsync(string.Empty, "pipely.executions", System.Text.Encoding.UTF8.GetBytes(body));
        }
    }

    private static async Task<Guid> RunAsync(HttpClient client, Guid flowId, CancellationToken ct)
    {
        var run = await client.PostAsync($"/api/v1/flows/{flowId}/run", null, ct);
        run.EnsureSuccessStatusCode();
        return (await run.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> PublishHttpFlowAsync(HttpClient client, string url, CancellationToken ct)
    {
        var created = await client.PostAsJsonAsync("/api/v1/flows", new { name = "slow" }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new object[]
            {
                new { id = "start", type = "trigger.manual", name = "Start", typeVersion = 1, position = new { x = 0, y = 0 } },
                new { id = "http", type = "action.http", name = "Call", typeVersion = 1, position = new { x = 200, y = 0 }, parameters = new { url } },
            },
            edges = new[] { new { from = "start", fromPort = "main", to = "http" } },
        };
        (await client.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "slow", definition }, ct)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/v1/flows/{id}/publish", null, ct)).EnsureSuccessStatusCode();
        return id;
    }
}
