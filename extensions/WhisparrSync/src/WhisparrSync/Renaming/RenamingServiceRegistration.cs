using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Import;
using WhisparrSync.Setup;

namespace WhisparrSync.Renaming;

/// <summary>Registers what waits for Renamer.</summary>
internal static class RenamingServiceRegistration
{
    internal static IServiceCollection AddRenaming(this IServiceCollection services)
    {
        services.AddSingleton(services => new RenamerFollowUp(
            services.GetRequiredService<RenamerPresence>(),
            services.GetRequiredService<FollowUpScanCoalescer>(),
            // What Cove's event bus does with this event, except that it can be awaited.
            videoId => Task.Run(() => services.GetRequiredService<ExtensionManager>()
                .DispatchEventAsync(new ExtensionEvent("video.updated", "video", videoId)))));
        return services;
    }
}
