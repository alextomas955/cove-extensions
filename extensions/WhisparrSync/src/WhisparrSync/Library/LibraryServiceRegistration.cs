using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Library;

/// <summary>Registers the reads of the library and its sync.</summary>
internal static class LibraryServiceRegistration
{
    internal static IServiceCollection AddLibrary(this IServiceCollection services)
    {
        services.AddScoped<LibraryStatusPort>();
        services.AddScoped<LibraryCardIdentityPort>();
        services.AddScoped<LibrarySceneIdentityPort>();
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
