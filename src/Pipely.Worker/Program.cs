using Pipely.Infrastructure;
using Pipely.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddPipelyWorker(builder.Configuration);

var host = builder.Build();
await host.Services.MigratePipelyDatabaseAsync();
await host.RunAsync();
