using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Whisparr;

/// <summary>Registers what reaches Whisparr.</summary>
internal static class WhisparrServiceRegistration
{
    internal static IServiceCollection AddWhisparr(this IServiceCollection services)
    {
        // The host stands the AddHttpClient stack up before this call.
        WhisparrTransport.Register(services);

        services.AddScoped<WhisparrTargets>();
        services.AddScoped<NotificationPort>();

        // A gate held per scope would hold back no other request, and a locked metadata source would be
        // asked for again on every request.
        services.AddSingleton<SerialGate<NotificationPort>>();
        services.AddSingleton<MetadataSourcePort>();
        return services;
    }
}
