using Microsoft.Extensions.DependencyInjection;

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
        services.AddScoped<CallbackAddressing>();
        services.AddScoped<CallbackRegistering>();
        services.AddScoped<CallbackRepair>();
        services.AddSingleton<MachineAddressSource>(CallbackCandidates.OfThisMachine);
        return services;
    }
}
