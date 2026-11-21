using Microsoft.AspNetCore.DataProtection;
using Pipely.Api.Features.Auth;
using Pipely.Api.Features.Executions;
using Pipely.Api.Features.Flows;
using Pipely.Api.Features.Users;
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
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddPipelyPersistence(builder.Configuration);
builder.Services.AddPipelyIdentity();
builder.Services.AddPipelyMessaging(builder.Configuration);
builder.Services.AddSignalR().AddJsonProtocol(o =>
    o.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddHostedService<ExecutionEventRelay>();
// Persist keys so auth cookies (and, later, encrypted credentials) survive container restarts.
builder.Services.AddDataProtection()
    .SetApplicationName("Pipely")
    .PersistKeysToFileSystem(new DirectoryInfo(builder.Configuration["DataProtection:KeysPath"] ?? "data/keys"));
builder.Services.AddHealthChecks().AddDbContextCheck<Pipely.Infrastructure.Persistence.PipelyDbContext>("sqlite");

var app = builder.Build();

await app.Services.MigratePipelyDatabaseAsync();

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
    .MapExecutions();

app.MapHub<ExecutionHub>(ExecutionHub.Path);

await app.RunAsync();

/// <summary>Entry point marker for WebApplicationFactory in integration tests.</summary>
public partial class Program;
