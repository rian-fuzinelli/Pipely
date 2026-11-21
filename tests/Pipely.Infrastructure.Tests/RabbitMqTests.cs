using System.Text.Json;
using Microsoft.Extensions.Options;
using Pipely.Application.Executions;
using Pipely.Infrastructure.Messaging;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace Pipely.Infrastructure.Tests;

public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _container = new RabbitMqBuilder("rabbitmq:4-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

public sealed class RabbitMqTests(RabbitMqFixture rabbit) : IClassFixture<RabbitMqFixture>, IAsyncDisposable
{
    private readonly RabbitMqConnection _connection = new(Options.Create(new RabbitMqOptions { ConnectionString = rabbit.ConnectionString }));

    [Fact]
    public async Task Dispatcher_EnqueuesDurableMessageOnExecutionsQueue()
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        await using var dispatcher = new RabbitMqExecutionDispatcher(_connection);

        await dispatcher.EnqueueAsync(new ExecutionRequested(id), ct);

        await using var channel = await _connection.CreateChannelAsync(ct: ct);
        BasicGetResult? message = null;
        for (var i = 0; i < 50 && message is null; i++)
        {
            message = await channel.BasicGetAsync(Topology.ExecutionsQueue, autoAck: true, ct);
            await Task.Delay(20, ct);
        }

        Assert.NotNull(message);
        Assert.True(message.BasicProperties.Persistent);
        Assert.Equal(id, JsonSerializer.Deserialize<ExecutionRequested>(message.Body.Span, JsonSerializerOptions.Web)!.ExecutionId);
    }

    [Fact]
    public async Task Events_AreFannedOutToEverySubscriber()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = new TaskCompletionSource<ExecutionEvent>();
        var second = new TaskCompletionSource<ExecutionEvent>();
        await using var a = await _connection.SubscribeAsync<ExecutionEvent>(Topology.EventsExchange, e => { first.TrySetResult(e); return Task.CompletedTask; }, ct);
        await using var b = await _connection.SubscribeAsync<ExecutionEvent>(Topology.EventsExchange, e => { second.TrySetResult(e); return Task.CompletedTask; }, ct);
        await using var events = new RabbitMqExecutionEvents(_connection);

        var sent = new ExecutionEvent(Guid.NewGuid(), Guid.NewGuid(), ExecutionEventKind.Node, "Running", DateTimeOffset.UtcNow, "n1");
        await events.PublishAsync(sent, ct);

        Assert.Equal(sent, await first.Task.WaitAsync(TimeSpan.FromSeconds(10), ct));
        Assert.Equal(sent, await second.Task.WaitAsync(TimeSpan.FromSeconds(10), ct));
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
