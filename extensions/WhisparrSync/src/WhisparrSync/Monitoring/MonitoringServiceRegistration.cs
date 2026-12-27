using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Monitoring;

/// <summary>Registers what reads and changes a monitored studio or performer.</summary>
internal static class MonitoringServiceRegistration
{
    internal static IServiceCollection AddMonitoring(this IServiceCollection services)
    {
        services.AddScoped<EntityMonitoring>();
        services.AddScoped<MonitoringEndpoints>();
        services.AddScoped<MissingTrackEndpoints>();
        services.AddScoped<BulkVerbs>();
        services.AddScoped<BulkLinking>();
        services.AddScoped<MonitoringBulkJob>();
        services.AddScoped<AddMyScenesAimReader>();
        services.AddScoped<AddMyScenesJob>();
        return services;
    }
}
