using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Library;

/// <summary>Registers the reads of the library.</summary>
internal static class LibraryServiceRegistration
{
    internal static IServiceCollection AddLibrary(this IServiceCollection services)
    {
        services.AddScoped<LibraryStatusPort>();
        services.AddScoped<LibraryCardIdentityPort>();
        services.AddScoped<LibrarySceneIdentityPort>();
        services.AddScoped<EntityFiles>();
        services.AddScoped<OwnedScenePort>();

        return services;
    }
}
