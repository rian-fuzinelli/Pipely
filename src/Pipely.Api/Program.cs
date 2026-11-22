using Pipely.Api.Features.Auth;
using Pipely.Api.Features.Credentials;
using Pipely.Api.Features.Executions;
using Pipely.Api.Features.Flows;
using Pipely.Api.Features.Hooks;
using Pipely.Api.Features.Nodes;
using Pipely.Api.Features.Schedules;
using Pipely.Api.Features.Users;
using Pipely.Api.Hosting;
using Pipely.Infrastructure;
using Pipely.Infrastructure.Identity;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, config) => config
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(new Serilog.Formatting.Compact.RenderedCompactJsonFormatter()));

builder.Services.AddProblemDetails();
builder.Services.AddPipelyHardening(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddPipelyPersistence(builder.Configuration);
builder.Services.AddPipelyIdentity();
builder.Services.AddPipelyMessaging(builder.Configuration);
builder.Services.AddScoped<Pipely.Application.Executions.ExecutionStarter>();
builder.Services.AddSignalR().AddJsonProtocol(o =>
    o.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddHostedService<ExecutionEventRelay>();
builder.Services.AddPipelyCredentials(builder.Configuration);
var nodeCatalog = Pipely.Engine.Plugins.NodeCatalog.Build(
    typeof(Pipely.Nodes.NodesSetup).Assembly,
    builder.Configuration[$"{Pipely.Engine.Plugins.PluginOptions.Section}:Path"] ?? new Pipely.Engine.Plugins.PluginOptions().Path);
builder.Services.AddSingleton(nodeCatalog);
builder.Services.AddSingleton(nodeCatalog.Registry);
builder.Services.AddHealthChecks().AddDbContextCheck<Pipely.Infrastructure.Persistence.PipelyDbContext>("sqlite");

var app = builder.Build();

await app.Services.MigratePipelyDatabaseAsync();

app.UsePipelyHardening();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();

app.MapGroup("/api/v1")
    .MapAuth()
    .MapUsers()
    .MapFlows()
    .MapExecutions()
    .MapCredentials()
    .MapNodeCatalog()
    .MapSchedules()
    .MapPlugins();

app.MapHub<ExecutionHub>(ExecutionHub.Path);
app.MapWebhookTriggers();

await app.RunAsync();

/// <summary>Entry point marker for WebApplicationFactory in integration tests.</summary>
public partial class Program;
