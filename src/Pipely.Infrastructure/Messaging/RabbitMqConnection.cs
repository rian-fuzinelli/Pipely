using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Pipely.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string Section = "RabbitMq";

    public string ConnectionString { get; set; } = "amqp://pipely:pipely@localhost:5672";
}

/// <summary>Names of the broker objects Pipely declares.</summary>
public static class Topology
{
    /// <summary>Durable work queue: one message per execution to run or resume.</summary>
    public const string ExecutionsQueue = "pipely.executions";

    /// <summary>Fanout of progress events from the Worker to every API instance.</summary>
    public const string EventsExchange = "pipely.events";

    /// <summary>Fanout of control messages (cancel) from the API to the Worker.</summary>
    public const string ControlExchange = "pipely.control";
}

/// <summary>One shared broker connection per process, opened lazily; topology is declared on first use.</summary>
public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options) : IAsyncDisposable
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    /// <param name="publisherConfirms">Publishes complete only once the broker has the message.</param>
    /// <param name="consumerConcurrency">
    /// Deliveries handled at the same time. The client's default is 1, whatever the prefetch count is.
    /// </param>
    /// <param name="ct">Cancels opening the channel.</param>
    public async Task<IChannel> CreateChannelAsync(bool publisherConfirms = false, ushort consumerConcurrency = 1, CancellationToken ct = default)
    {
        var connection = await GetConnectionAsync(ct);
        return await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirms, publisherConfirms, consumerDispatchConcurrency: consumerConcurrency), ct);
    }

    /// <summary>Consumes an exchange through a private, auto-deleted queue (every subscriber gets every message).</summary>
    public async Task<IChannel> SubscribeAsync<T>(string exchange, Func<T, Task> handler, CancellationToken ct)
    {
        var channel = await CreateChannelAsync(ct: ct);
        var queue = await channel.QueueDeclareAsync(queue: string.Empty, durable: false, exclusive: true, autoDelete: true, cancellationToken: ct);
        await channel.QueueBindAsync(queue.QueueName, exchange, routingKey: string.Empty, cancellationToken: ct);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            if (JsonSerializer.Deserialize<T>(delivery.Body.Span, Json) is { } message)
            {
                await handler(message);
            }
        };
        await channel.BasicConsumeAsync(queue.QueueName, autoAck: true, consumer, ct);
        return channel;
    }

    private async Task<IConnection> GetConnectionAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        await _gate.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            var factory = new ConnectionFactory
            {
                Uri = new Uri(options.Value.ConnectionString),
                ClientProvidedName = AppDomain.CurrentDomain.FriendlyName,
            };
            _connection = await factory.CreateConnectionAsync(ct);

            await using var channel = await _connection.CreateChannelAsync(cancellationToken: ct);
            await channel.QueueDeclareAsync(Topology.ExecutionsQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
            await channel.ExchangeDeclareAsync(Topology.EventsExchange, ExchangeType.Fanout, durable: true, cancellationToken: ct);
            await channel.ExchangeDeclareAsync(Topology.ControlExchange, ExchangeType.Fanout, durable: true, cancellationToken: ct);
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _gate.Dispose();
    }
}
