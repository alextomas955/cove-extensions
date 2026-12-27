using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Connection;

/// <summary>Registers the stored connection and its test.</summary>
internal static class ConnectionServiceRegistration
{
    internal static IServiceCollection AddConnection(this IServiceCollection services)
    {
        services.AddScoped<CredentialPort>();
        services.AddScoped<ConnectionTester>();
        services.AddScoped<ConnectionTestRunner>();

        return services;
    }
}
