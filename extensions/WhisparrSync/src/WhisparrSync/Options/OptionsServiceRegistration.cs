using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Options;

/// <summary>Registers the writes of the stored options.</summary>
internal static class OptionsServiceRegistration
{
    internal static IServiceCollection AddStoredOptions(this IServiceCollection services)
    {
        services.AddScoped<OptionsWriter>();

        // A gate held per scope would hold back no other request.
        services.AddSingleton<SerialGate<OptionsWriter>>();
        return services;
    }
}
