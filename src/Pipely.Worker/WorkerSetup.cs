using Pipely.Application.Abstractions;
using Pipely.Application.Executions;
using Pipely.Engine;
using Pipely.Engine.Plugins;
using Pipely.Infrastructure;
using Pipely.Nodes;
using Pipely.Worker.Scheduling;
using Quartz;

namespace Pipely.Worker;

public static class WorkerSetup
{
    /// <summary>Everything the Worker process needs; also used by integration tests to host a worker in-process.</summary>
    public static IServiceCollection AddPipelyWorker(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddPipelyPersistence(configuration);
        services.AddPipelyMessaging(configuration);

        var catalog = NodeCatalog.Build(
            typeof(NodesSetup).Assembly,
            configuration[$"{PluginOptions.Section}:Path"] ?? new PluginOptions().Path);
        services.AddSingleton(catalog);
        services.AddSingleton(catalog.Registry);
        services.AddHostedService<PluginReport>();
        services.AddPipelyBuiltInNodes();

        services.Configure<FlowRunnerOptions>(configuration.GetSection(FlowRunnerOptions.Section));
        services.Configure<WorkerOptions>(configuration.GetSection(WorkerOptions.Section));
        services.AddPipelyCredentials(configuration);
        services.AddScoped<FlowRunner>();
        services.AddScoped<ExecutionStarter>();
        services.AddHostedService<ExecutionConsumer>();
        services.Configure<HeartbeatOptions>(configuration.GetSection(HeartbeatOptions.Section));
        services.AddHostedService<Heartbeat>();

        // Triggers: schedules (Quartz, in-memory, rebuilt from flows) and folder watchers.
        services.Configure<TriggerSyncOptions>(configuration.GetSection(TriggerSyncOptions.Section));
        services.AddQuartz();
        services.AddQuartzHostedService(o => o.WaitForJobsToComplete = true);
        services.AddSingleton<CronSync>();
        services.AddHostedService(sp => sp.GetRequiredService<CronSync>());
        services.Configure<FolderWatchOptions>(configuration.GetSection(FolderWatchOptions.Section));
        services.AddSingleton<FolderWatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<FolderWatcher>());
        services.AddHostedService<RetentionJob>();
        return services;
    }
}
