using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Renaming;

/// <summary>Registers what keeps Whisparr and Renamer from renaming the same files.</summary>
internal static class RenamingServiceRegistration
{
    internal static IServiceCollection AddRenaming(this IServiceCollection services)
    {
        services.AddSingleton<RenamerPresence>();
        services.AddScoped<WhisparrRenaming>();
        return services;
    }
}
