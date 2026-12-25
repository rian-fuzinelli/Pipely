using System.Text.Json;
using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using RabbitMQ.Client;

namespace Pipely.Infrastructure.Messaging;

/// <summary>Serializes publishes on one channel; channels are not thread-safe.</summary>
internal sealed class ChannelPublisher(RabbitMqConnection connection, bool confirms) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync<T>(string exchange, string routingKey, T message, CancellationToken ct)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, RabbitMqConnection.Json);
        var properties = new BasicProperties { ContentType = "application/json", Persistent = confirms };

        await _gate.WaitAsync(ct);
        try
        {
            if (_channel is not { IsOpen: true })
            {
                _channel = await connection.CreateChannelAsync(confirms, ct: ct);
            }

            // With publisher confirms enabled this completes only once the broker has the message.
            await _channel.BasicPublishAsync(exchange, routingKey, mandatory: false, properties, body, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        _gate.Dispose();
    }
}

internal sealed class RabbitMqExecutionDispatcher(RabbitMqConnection connection) : IExecutionDispatcher, IAsyncDisposable
{
    private readonly ChannelPublisher _publisher = new(connection, confirms: true);

    public Task EnqueueAsync(ExecutionRequested message, CancellationToken cancellationToken = default) =>
        _publisher.PublishAsync(exchange: string.Empty, Topology.ExecutionsQueue, message, cancellationToken);

    public Task CancelAsync(CancelExecution message, CancellationToken cancellationToken = default) =>
        _publisher.PublishAsync(Topology.ControlExchange, string.Empty, message, cancellationToken);

    public ValueTask DisposeAsync() => _publisher.DisposeAsync();
}

internal sealed class RabbitMqExecutionEvents(RabbitMqConnection connection) : IExecutionEvents, IAsyncDisposable
{
    private readonly ChannelPublisher _publisher = new(connection, confirms: false);

    public Task PublishAsync(ExecutionEvent executionEvent, CancellationToken cancellationToken = default) =>
        _publisher.PublishAsync(Topology.EventsExchange, string.Empty, executionEvent, cancellationToken);

    public ValueTask DisposeAsync() => _publisher.DisposeAsync();
}
