using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Connection;

/// <summary>Registers the stored connection and the callback.</summary>
internal static class ConnectionServiceRegistration
{
    internal static IServiceCollection AddConnection(this IServiceCollection services)
    {
        services.AddScoped<CredentialPort>();
        services.AddScoped<CallbackSecretPort>();
        services.AddScoped<ConnectionTester>();
        services.AddScoped<ConnectionTestRunner>();
        services.AddScoped<ImportWebhook>();
        services.AddScoped<CallbackRegistrar>();
        services.AddScoped<CallbackViewReader>();
        services.AddScoped<CallbackRepair>();

        // A gate held per scope would hold back no other request.
        services.AddSingleton<SerialGate<ImportWebhook>>();
        services.AddSingleton<MachineAddressSource>(CallbackCandidates.OfThisMachine);
        return services;
    }
}
