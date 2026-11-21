using Pipely.Application.Abstractions;
using Pipely.Engine;
using Pipely.Infrastructure;
using Pipely.Nodes;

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
        registry.RegisterAssembly(typeof(Pipely.Nodes.NodesSetup).Assembly);
        services.AddSingleton(registry);
        services.AddPipelyBuiltInNodes();

        services.Configure<FlowRunnerOptions>(configuration.GetSection(FlowRunnerOptions.Section));
        services.Configure<WorkerOptions>(configuration.GetSection(WorkerOptions.Section));
        services.AddPipelyCredentials(configuration);
        services.AddScoped<FlowRunner>();
        services.AddHostedService<ExecutionConsumer>();
        return services;
    }
}
