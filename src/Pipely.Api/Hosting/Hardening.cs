using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;

namespace Pipely.Api.Hosting;

/// <summary>Limits per client IP, per minute. Exceeding one returns 429.</summary>
public sealed class RateLimitOptions
{
    public const string Section = "RateLimits";

    /// <summary>Login and first-run setup: slows down password guessing (Identity also locks out after 5 failures).</summary>
    public int AuthPerMinute { get; set; } = 10;

    /// <summary>Incoming webhook triggers.</summary>
    public int WebhooksPerMinute { get; set; } = 120;
}

public static class Hardening
{
    public const string AuthPolicy = "auth";
    public const string WebhooksPolicy = "webhooks";

    public static IServiceCollection AddPipelyHardening(this IServiceCollection services, IConfiguration configuration)
    {
        var limits = configuration.GetSection(RateLimitOptions.Section).Get<RateLimitOptions>() ?? new RateLimitOptions();

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(AuthPolicy, ctx => PerIp(ctx, AuthPolicy, limits.AuthPerMinute));
            o.AddPolicy(WebhooksPolicy, ctx => PerIp(ctx, WebhooksPolicy, limits.WebhooksPerMinute));
        });

        // Behind the bundled Caddy (or any reverse proxy), trust X-Forwarded-For/Proto so rate limits see the
        // real client IP and the auth cookie is marked Secure. Only enable it when the API isn't directly reachable.
        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        return services;
    }

    public static WebApplication UsePipelyHardening(this WebApplication app)
    {
        if (app.Configuration.GetValue<bool>("ForwardedHeaders:Enabled"))
        {
            app.UseForwardedHeaders();
        }

        app.UseRateLimiter();
        return app;
    }

    private static RateLimitPartition<string> PerIp(HttpContext context, string policy, int permitsPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(
            $"{policy}:{context.Connection.RemoteIpAddress}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
}
