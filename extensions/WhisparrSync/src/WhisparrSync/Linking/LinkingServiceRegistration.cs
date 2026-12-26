using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Linking;

/// <summary>Registers what links the library's files for Whisparr.</summary>
internal static class LinkingServiceRegistration
{
    internal static IServiceCollection AddLinking(this IServiceCollection services)
    {
        services.AddSingleton<LinkingSizes>();
        services.AddScoped<ListedPerformerPort>();
        services.AddScoped<PerformerLister>();
        services.AddScoped<FileRefusalLog>();
        services.AddScoped<TreeReconcileStep>();
        services.AddScoped<TreeSweepStep>();
        services.AddScoped<LinkAiming>();
        services.AddScoped<SceneLinking>();
        services.AddScoped<LinkEntityFilesJob>();
        services.AddScoped<LinkSceneFileJob>();
        services.AddScoped<LinkAddedFilesJob>();
        services.AddScoped<LinkDownloadsJob>();
        services.AddSingleton<DownloadLinkQueue>();

        // Each is written in one scope and read in another.
        services.AddSingleton<ArrivedScenes>();
        services.AddSingleton<AddedFilesLinkState>();
        return services;
    }
}
