using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Missing;

internal static class MissingServiceRegistration
{
    // Each is scoped, because each takes either the per-request database context or the provider
    // resolved from the host's own per-request configuration.
    internal static IServiceCollection AddMissing(this IServiceCollection services)
    {
        // One slot for the last entity's catalogue, shared by every request, so the count beside a
        // tab and the page under it are one read of the instance.
        services.AddSingleton<InstanceCatalogueCache>();
        services.AddScoped<OwnedScenePort>();
        services.AddScoped<MissingIdentityResolver>();
        services.AddScoped<MissingSetReader>();
        services.AddScoped<MissingPagePlanner>();
        services.AddScoped<MissingEndpoints>();
        services.AddScoped<MissingTrackEndpoints>();
        services.AddScoped<MissingBulkEndpoints>();
        services.AddScoped<MissingCardEndpoints>();
        services.AddScoped<HeldSceneRows>();
        services.AddScoped<SceneMarker>();
        services.AddScoped<MissingBulkJob>();
        services.AddScoped<MissingSearchJob>();
        return services;
    }
}
