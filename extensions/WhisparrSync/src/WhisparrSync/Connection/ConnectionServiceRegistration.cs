using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Connection;

/// <summary>Registers the stored connection, the writes of the stored options, and the Whisparr the connection names.</summary>
internal static class ConnectionServiceRegistration
{
    internal static IServiceCollection AddConnection(this IServiceCollection services)
    {
        services.AddScoped<CredentialPort>();
        services.AddScoped<OptionsWriter>();

        // A gate held per scope would hold back no other request.
        services.AddSingleton<SerialGate<OptionsWriter>>();

        services.AddScoped<ConnectionTester>();
        services.AddScoped<ConnectionTestRunner>();
        services.AddScoped<WhisparrTargets>();
        services.AddScoped<HeldEntityReader>();

        // Held per scope, a locked metadata source would be asked for again on every request.
        services.AddSingleton<MetadataSourcePort>();
        return services;
    }
}
