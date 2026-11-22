using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pipely.Application.Abstractions;
using Pipely.Infrastructure.Credentials;
using Pipely.Infrastructure.Messaging;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPipelyPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Pipely")
            ?? throw new InvalidOperationException("Connection string 'Pipely' is not configured.");

        services.AddDbContext<PipelyDbContext>(o => o.UseSqlite(connectionString));
        services.AddScoped<IPipelyDbContext>(sp => sp.GetRequiredService<PipelyDbContext>());
        return services;
    }

    public static IServiceCollection AddPipelyMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.Section));
        services.AddSingleton<RabbitMqConnection>();
        services.AddSingleton<IExecutionDispatcher, RabbitMqExecutionDispatcher>();
        services.AddSingleton<IExecutionEvents, RabbitMqExecutionEvents>();
        return services;
    }

    /// <summary>
    /// Shared key ring for auth cookies and the credential vault. API and Worker must point at the same directory.
    /// </summary>
    public static IServiceCollection AddPipelyCredentials(this IServiceCollection services, IConfiguration configuration)
    {
        var dataProtection = services.AddDataProtection()
            .SetApplicationName("Pipely")
            .PersistKeysToFileSystem(new DirectoryInfo(configuration["DataProtection:KeysPath"] ?? "data/keys"));

        // Optional: encrypt the key ring at rest with a certificate (PFX). Without it, keys are stored in plain XML and
        // ASP.NET logs a warning; anyone who can read the data volume could then decrypt saved credentials.
        if (configuration["DataProtection:CertificatePath"] is { Length: > 0 } certificatePath)
        {
            var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(
                certificatePath, configuration["DataProtection:CertificatePassword"]);
            dataProtection.ProtectKeysWithCertificate(certificate);
        }
        services.AddSingleton<CredentialProtector>();
        services.AddScoped<ICredentialVault, DataProtectionCredentialVault>();
        return services;
    }

    /// <summary>
    /// Applies migrations and switches SQLite to WAL so the API and the Worker can share the file.
    /// </summary>
    public static async Task MigratePipelyDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PipelyDbContext>();

        var dataSource = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await db.Database.MigrateAsync(ct);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
    }
}
