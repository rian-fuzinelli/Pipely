using Pipely.Application.Abstractions;
using Pipely.Engine;
using Pipely.Infrastructure;

namespace Pipely.Worker;

public static class WorkerSetup
{
    /// <summary>Everything the Worker process needs; also used by integration tests to host a worker in-process.</summary>
    public static IServiceCollection AddPipelyWorker(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddPipelyPersistence(configuration);
        services.AddPipelyMessaging(configuration);

        var registry = new NodeRegistry();
        registry.RegisterAssembly(typeof(Pipely.Nodes.ManualTrigger).Assembly);
        services.AddSingleton(registry);

        services.Configure<FlowRunnerOptions>(configuration.GetSection(FlowRunnerOptions.Section));
        services.Configure<WorkerOptions>(configuration.GetSection(WorkerOptions.Section));
        services.AddSingleton<ICredentialVault, UnavailableCredentialVault>();
        services.AddScoped<FlowRunner>();
        services.AddHostedService<ExecutionConsumer>();
        return services;
    }

    /// <summary>Placeholder until the encrypted credential vault lands (slice 3).</summary>
    private sealed class UnavailableCredentialVault : ICredentialVault
    {
        public Task<System.Text.Json.Nodes.JsonObject?> GetAsync(Guid credentialId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Credentials are not available yet.");
    }
}
