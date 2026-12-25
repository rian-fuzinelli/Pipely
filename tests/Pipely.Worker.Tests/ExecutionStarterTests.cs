extern alias worker;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Domain.Executions;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Worker.Tests;

public sealed class ExecutionStarterTests : IAsyncLifetime
{
    private readonly DisconnectingDispatcher _dispatcher = new();
    private readonly TriggerHarness _h;

    public ExecutionStarterTests() => _h = new TriggerHarness(services => services.AddSingleton<IExecutionDispatcher>(_dispatcher));

    public async ValueTask InitializeAsync() => await _h.InitializeAsync();

    [Fact]
    public async Task CallerDisconnecting_AfterTheExecutionIsSaved_DoesNotLeaveItOutOfTheQueue()
    {
        var flowId = await _h.CreateFlowAsync("trigger.webhook", new { });
        await using var scope = _h.Services.CreateAsyncScope();
        var version = await scope.ServiceProvider.GetRequiredService<PipelyDbContext>().Flows
            .Where(f => f.Id == flowId).Select(f => f.CurrentVersionId!.Value).SingleAsync(TestContext.Current.CancellationToken);

        var result = await scope.ServiceProvider.GetRequiredService<ExecutionStarter>()
            .StartAsync(flowId, version, TriggerKind.Webhook, [], cancellationToken: _dispatcher.Caller.Token);

        Assert.Equal(StartOutcome.Queued, result.Outcome);
        Assert.Equal([result.Execution!.Id], _dispatcher.Enqueued);
    }

    public async ValueTask DisposeAsync()
    {
        await _h.DisposeAsync();
        _dispatcher.Caller.Dispose();
    }

    /// <summary>The caller goes away right when the message is about to be published.</summary>
    private sealed class DisconnectingDispatcher : IExecutionDispatcher
    {
        public CancellationTokenSource Caller { get; } = new();

        public List<Guid> Enqueued { get; } = [];

        public Task EnqueueAsync(ExecutionRequested message, CancellationToken cancellationToken = default)
        {
            Caller.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            Enqueued.Add(message.ExecutionId);
            return Task.CompletedTask;
        }

        public Task CancelAsync(CancelExecution message, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
