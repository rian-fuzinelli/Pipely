extern alias worker;

using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Pipely.Domain.Users;
using Pipely.Infrastructure;
using Testcontainers.RabbitMq;
using WorkerSetup = worker::Pipely.Worker.WorkerSetup;

namespace Pipely.Api.Tests.EndToEnd;

/// <summary>One RabbitMQ container shared by the end-to-end tests of a class.</summary>
public sealed class RabbitMqFixture : IAsyncLifetime
{
    private readonly RabbitMqContainer _container = new RabbitMqBuilder("rabbitmq:4-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

/// <summary>The real API plus an in-process Worker sharing one SQLite file and one broker.</summary>
internal sealed class PipelyStack : IAsyncDisposable
{
    private IHost? _worker;

    public PipelyStack(string rabbitConnectionString) => Api = new PipelyApiFactory(rabbitConnectionString);

    public PipelyApiFactory Api { get; }

    public async Task StartWorkerAsync(CancellationToken ct)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Pipely"] = Api.ConnectionString,
            ["RabbitMq:ConnectionString"] = Api.RabbitConnectionString,
            ["Worker:MaxConcurrency"] = "2",
        });
        WorkerSetup.AddPipelyWorker(builder.Services, builder.Configuration);
        _worker = builder.Build();
        await _worker.Services.MigratePipelyDatabaseAsync(ct);
        await _worker.StartAsync(ct);
    }

    public async Task StopWorkerAsync()
    {
        if (_worker is not null)
        {
            await _worker.StopAsync(CancellationToken.None);
            _worker.Dispose();
            _worker = null;
        }
    }

    /// <summary>Creates and publishes a flow made of a manual trigger only; returns its id.</summary>
    public static async Task<Guid> PublishManualFlowAsync(HttpClient client, CancellationToken ct)
    {
        var created = await client.PostAsJsonAsync("/api/v1/flows", new { name = "e2e" }, ct);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var definition = new
        {
            nodes = new[] { new { id = "start", type = "trigger.manual", name = "Start", typeVersion = 1, position = new { x = 0, y = 0 } } },
            edges = Array.Empty<object>(),
        };
        (await client.PutAsJsonAsync($"/api/v1/flows/{id}", new { name = "e2e", definition }, ct)).EnsureSuccessStatusCode();
        (await client.PostAsync($"/api/v1/flows/{id}/publish", null, ct)).EnsureSuccessStatusCode();
        return id;
    }

    public static async Task<JsonElement> WaitForStatusAsync(HttpClient client, Guid executionId, string status, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (true)
        {
            var detail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/executions/{executionId}", ct);
            var current = detail.GetProperty("execution").GetProperty("status").GetString();
            if (current == status)
            {
                return detail;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException($"Execution {executionId} is {current}, expected {status}.");
            }

            await Task.Delay(100, ct);
        }
    }

    /// <summary>A SignalR connection authenticated with a fresh login cookie of the given role.</summary>
    public async Task<HubConnection> ConnectHubAsync(Role role, CancellationToken ct)
    {
        using var login = await Api.UserAsync(role);
        var raw = Api.CreateClient(new() { HandleCookies = false });
        var email = (await login.GetFromJsonAsync<JsonElement>("/api/v1/auth/me", ct)).GetProperty("email").GetString();
        var response = await raw.PostAsJsonAsync("/api/v1/auth/login", new { email, password = PipelyApiFactory.Password }, ct);
        var cookie = response.Headers.GetValues("Set-Cookie").First().Split(';')[0];

        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(Api.Server.BaseAddress, "hubs/executions"), o =>
            {
                o.Transports = HttpTransportType.LongPolling;
                o.HttpMessageHandlerFactory = _ => Api.Server.CreateHandler();
                o.Headers["Cookie"] = cookie;
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()))
            .Build();
        await connection.StartAsync(ct);
        return connection;
    }

    public async ValueTask DisposeAsync()
    {
        await StopWorkerAsync();
        await Api.DisposeAsync();
    }
}
