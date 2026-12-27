using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Syncing;

/// <summary>Registers the sync of the library to Whisparr and the count of what it would do.</summary>
internal static class SyncingServiceRegistration
{
    internal static IServiceCollection AddSyncing(this IServiceCollection services)
    {
        services.AddScoped<SyncCount>();
        services.AddScoped<CountWhatWouldSyncJob>();
        services.AddScoped<SyncLibraryAiming>();
        services.AddScoped<SyncLibraryWalk>();
        services.AddScoped<SyncLibraryJob>();

        // Filled by a job in one scope and read by a later request in another.
        services.AddSingleton<SyncPreviewCache>();

        return services;
    }
}
