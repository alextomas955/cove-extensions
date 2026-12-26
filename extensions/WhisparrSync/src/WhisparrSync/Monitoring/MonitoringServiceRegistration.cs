using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Monitoring;

/// <summary>Registers what reads and changes a monitored studio or performer.</summary>
internal static class MonitoringServiceRegistration
{
    internal static IServiceCollection AddMonitoring(this IServiceCollection services)
    {
        services.AddScoped<HeldEntityReader>();
        services.AddScoped<EntityMonitoring>();
        services.AddScoped<EntityFolderPort>();
        services.AddScoped<MonitoringEndpoints>();
        services.AddScoped<BulkVerbs>();
        services.AddScoped<BulkLinking>();
        services.AddScoped<MonitorSelectionJob>();
        services.AddScoped<AddMyScenesAimReader>();
        services.AddScoped<AddMyScenesJob>();
        return services;
    }
}
