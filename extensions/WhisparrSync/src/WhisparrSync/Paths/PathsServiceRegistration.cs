using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Paths;

/// <summary>Registers the library's own folders.</summary>
internal static class PathsServiceRegistration
{
    internal static IServiceCollection AddPaths(this IServiceCollection services)
    {
        services.AddScoped<LibraryRoots>();
        return services;
    }
}
