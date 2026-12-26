using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Renaming;

/// <summary>Registers what keeps Whisparr and Renamer from renaming the same files.</summary>
internal static class RenamingServiceRegistration
{
    internal static IServiceCollection AddRenaming(this IServiceCollection services)
    {
        services.AddSingleton<RenamerPresence>();
        services.AddScoped<WhisparrRenaming>();

        // Written by a delivery and read by the worker and a job.
        services.AddSingleton<RenamerFollowUp>();
        return services;
    }
}
