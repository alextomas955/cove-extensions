using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Scene;

/// <summary>Registers the reads and the actions of one scene.</summary>
internal static class SceneServiceRegistration
{
    internal static IServiceCollection AddScene(this IServiceCollection services)
    {
        services.AddScoped<SceneReader>();
        services.AddScoped<SceneActions>();
        services.AddScoped<SceneSelectionJob>();
        return services;
    }
}
