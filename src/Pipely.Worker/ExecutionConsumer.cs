using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Engine;
using Pipely.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using ExecutionStatus = Pipely.Domain.Executions.ExecutionStatus;

namespace Pipely.Worker;

public sealed class WorkerOptions
{
    public const string Section = "Worker";

    /// <summary>Executions run in parallel by this worker (RabbitMQ prefetch and dispatch concurrency).</summary>
    public ushort MaxConcurrency { get; set; } = 4;
}

/// <summary>
/// Consumes pipely.executions and runs each execution. A message is acked only after the run ends, so a crash
/// makes the broker redeliver it and the runner resumes from the last finished node.
/// On shutdown, running executions are allowed to finish within the host's shutdown timeout.
/// </summary>
public sealed partial class ExecutionConsumer(
    RabbitMqConnection rabbit,
    IServiceScopeFactory scopes,
    IOptions<WorkerOptions> options,
    ILogger<ExecutionConsumer> logger) : BackgroundService
{
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _running = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverOrphansAsync(stoppingToken);

        await using var control = await rabbit.SubscribeAsync<CancelExecution>(Topology.ControlExchange, OnCancelAsync, stoppingToken);
        await using var channel = await rabbit.CreateChannelAsync(consumerConcurrency: options.Value.MaxConcurrency, ct: stoppingToken);
        await channel.BasicQosAsync(0, options.Value.MaxConcurrency, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => OnDeliveryAsync(channel, delivery);
        await channel.BasicConsumeAsync(Topology.ExecutionsQueue, autoAck: false, consumer, stoppingToken);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Shutting down: stop taking new work, let in-flight executions finish.
            await channel.BasicCancelAsync(consumer.ConsumerTags[0], cancellationToken: CancellationToken.None);
            while (!_running.IsEmpty)
            {
                await Task.Delay(100, CancellationToken.None);
            }
        }
    }

    private async Task OnDeliveryAsync(IChannel channel, BasicDeliverEventArgs delivery)
    {
        if (ReadMessage(delivery) is not { } message)
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
            return;
        }

        using var cancel = new CancellationTokenSource();
        if (!_running.TryAdd(message.ExecutionId, cancel))
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false); // already running here
            return;
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FlowRunner>().RunAsync(message.ExecutionId, cancel.Token);
        }
        catch (Exception ex)
        {
            // The runner handles node failures itself; this is an engine or database fault.
            LogRunCrashed(ex, message.ExecutionId);
            await TryMarkFailedAsync(message.ExecutionId, ex.Message);
        }
        finally
        {
            _running.TryRemove(message.ExecutionId, out _);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        }
    }

    /// <summary>
    /// Null for a body that is not a valid message. It can never succeed, so the caller acks it: left unacked it would
    /// hold a prefetch slot forever, and enough of them would stop the worker.
    /// </summary>
    private ExecutionRequested? ReadMessage(BasicDeliverEventArgs delivery)
    {
        try
        {
            return JsonSerializer.Deserialize<ExecutionRequested>(delivery.Body.Span, JsonSerializerOptions.Web);
        }
        catch (JsonException ex)
        {
            LogMalformed(ex);
            return null;
        }
    }

    private Task OnCancelAsync(CancelExecution message)
    {
        if (_running.TryGetValue(message.ExecutionId, out var cts))
        {
            cts.Cancel();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Re-enqueues executions left Queued or Running, e.g. when the API saved one but crashed before publishing.
    /// Duplicates are harmless: the runner ignores finished executions and skips succeeded nodes.
    /// </summary>
    private async Task RecoverOrphansAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IPipelyDbContext>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IExecutionDispatcher>();

        var orphans = await db.Executions
            .Where(e => e.Status == ExecutionStatus.Queued || e.Status == ExecutionStatus.Running)
            .Select(e => e.Id)
            .ToListAsync(ct);

        foreach (var id in orphans)
        {
            await dispatcher.EnqueueAsync(new ExecutionRequested(id), ct);
        }

        if (orphans.Count > 0)
        {
            LogRecovered(orphans.Count);
        }
    }

    private async Task TryMarkFailedAsync(Guid executionId, string error)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IPipelyDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            if (await db.Executions.FindAsync(executionId) is { IsFinished: false } execution)
            {
                execution.Fail($"Engine error: {error}", clock.GetUtcNow());
                await db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            LogMarkFailedFailed(ex, executionId);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Dropped a malformed message from the executions queue")]
    private partial void LogMalformed(Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "Execution {ExecutionId} crashed the runner")]
    private partial void LogRunCrashed(Exception ex, Guid executionId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not mark execution {ExecutionId} as failed")]
    private partial void LogMarkFailedFailed(Exception ex, Guid executionId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Re-enqueued {Count} unfinished executions")]
    private partial void LogRecovered(int count);
}
