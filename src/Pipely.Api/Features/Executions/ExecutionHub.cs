using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Pipely.Application.Executions;
using Pipely.Infrastructure.Identity;
using Pipely.Infrastructure.Messaging;

namespace Pipely.Api.Features.Executions;

/// <summary>
/// Live execution progress. Clients call <see cref="Watch"/> for one execution (editor) or
/// <see cref="WatchAll"/> for execution-level changes (history list). Server pushes "event".
/// </summary>
[Authorize(Policy = Policies.Read)]
public sealed class ExecutionHub : Hub
{
    public const string Path = "/hubs/executions";
    public const string AllGroup = "executions";

    public static string GroupFor(Guid executionId) => $"execution:{executionId}";

    public Task Watch(Guid executionId) => Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(executionId));

    public Task Unwatch(Guid executionId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupFor(executionId));

    public Task WatchAll() => Groups.AddToGroupAsync(Context.ConnectionId, AllGroup);
}

/// <summary>Relays pipely.events from the broker to SignalR groups; reconnects if the broker is down.</summary>
public sealed partial class ExecutionEventRelay(
    RabbitMqConnection rabbit, IHubContext<ExecutionHub> hub, ILogger<ExecutionEventRelay> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var subscription = await rabbit.SubscribeAsync<ExecutionEvent>(
                    Topology.EventsExchange, e => RelayAsync(e, stoppingToken), stoppingToken);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogSubscribeFailed(ex, RetryDelay);
                await Task.Delay(RetryDelay, stoppingToken);
            }
        }
    }

    private async Task RelayAsync(ExecutionEvent e, CancellationToken ct)
    {
        await hub.Clients.Group(ExecutionHub.GroupFor(e.ExecutionId)).SendAsync("event", e, ct);
        if (e.Kind == ExecutionEventKind.Execution)
        {
            await hub.Clients.Group(ExecutionHub.AllGroup).SendAsync("event", e, ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event relay could not reach RabbitMQ; retrying in {Delay}")]
    private partial void LogSubscribeFailed(Exception ex, TimeSpan delay);
}
