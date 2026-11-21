using Microsoft.Extensions.DependencyInjection;
using Pipely.Nodes.Notifications;

namespace Pipely.Nodes;

public static class NodesSetup
{
    /// <summary>Services the built-in nodes take in their constructors.</summary>
    public static IServiceCollection AddPipelyBuiltInNodes(this IServiceCollection services)
    {
        services.AddHttpClient();
        services.AddSingleton<IMailSender, SmtpMailSender>();
        return services;
    }
}
