using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Identity;

namespace WhisparrSync.Missing;

internal static class MissingServiceRegistration
{
    // Each is scoped, because each takes either the per-request database context or the provider
    // resolved from the host's own per-request configuration.
    internal static IServiceCollection AddMissingDerivation(this IServiceCollection services)
    {
        // One slot for the last entity's catalogue, shared by every request, so the count beside a
        // tab and the page under it are one read of the instance.
        services.AddSingleton<InstanceCatalogueCache>();
        services.AddScoped<MissingEntryAccess>();
        services.AddScoped<OwnedScenePort>();
        services.AddScoped<EntityNamePort>();
        services.AddScoped<MissingIdentityResolver>();
        services.AddScoped<MissingPagePlanner>();
        services.AddScoped<MissingEndpoints>();
        services.AddScoped<SceneMarker>();
        services.AddScoped<ListedSceneMarker>();
        services.AddScoped<MissingSelectionJob>();
        services.AddScoped<MissingListJob>();
        return services;
    }
}
