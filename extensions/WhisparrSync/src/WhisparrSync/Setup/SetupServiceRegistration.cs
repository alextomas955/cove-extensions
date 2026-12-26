using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Setup;

/// <summary>Registers the setup check and what it changes.</summary>
internal static class SetupServiceRegistration
{
    internal static IServiceCollection AddSetup(this IServiceCollection services)
    {
        services.AddSingleton<RenamerPresence>();
        services.AddScoped<WhisparrRenaming>();
        services.AddScoped<SetupCheck>();
        services.AddScoped<LibraryPathCheck>();

        // Holds one reading, so gated requests that follow it within a minute reuse it.
        services.AddSingleton<SetupReadingHold>();

        // A gate held per scope would hold back no other request.
        services.AddSingleton<SerialGate<SettingChange>>();
        return services;
    }
}
