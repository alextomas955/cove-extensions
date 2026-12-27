using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Options;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

// The quality profile and the root folder an add names, with the root folder taken from the files of
// what is being added. Both are the instance's own, read rather than assumed: an add naming either one
// the instance does not hold is refused by it.
//
// An empty or unreadable list of either refuses before anything is sent. The instance refuses an add
// naming quality profile id zero, and a fresh instance declares no root folder to name.
internal sealed class AddDefaultsResolver(EntityFiles files, EntityRoot roots)
{
    internal static Task<Resolved<AddDefaults>> ForEntityInRequestAsync(
        IExtensionServiceScopeFactory scopes, WhisparrTarget target, MonitoredEntity entity, CancellationToken ct)
        => ForRequestAsync(scopes, target, held => held.FilesOf(entity.Kind, entity.CoveId), ct);

    internal static Task<Resolved<AddDefaults>> ForVideoInRequestAsync(
        IExtensionServiceScopeFactory scopes, WhisparrTarget target, int videoId, CancellationToken ct)
        => ForRequestAsync(scopes, target, held => held.FilesOf(videoId), ct);

    // For a run, whose services are System already. It records no library root that Whisparr does not
    // reach: the root of an "Add my scenes" run was read and recorded when the route enqueued it, and a bulk
    // monitor records what its own linking pass reads. A selection's run and a whole-catalogue run
    // record none.
    internal async Task<Resolved<AddDefaults>> ForEntityInRunAsync(
        WhisparrTarget target, MonitoredEntity entity, CancellationToken ct)
        => (await ComposeAsync(target, files.FilesOf(entity.Kind, entity.CoveId), ct).ConfigureAwait(false))
            .Defaults;

    // The values before any file is counted. An answer that is not a success lists nothing, so it is
    // refused as itself and not as an instance that offers none.
    internal static async Task<(Resolved<AddDefaults> Defaults, IReadOnlyList<OfferedRootFolder> RootFolders)>
        ReadRunWideAsync(WhisparrTarget target, CancellationToken ct)
    {
        var profiles = target.Counted(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false));
        if (Refusal.OfRead(profiles) is var noProfiles and not MonitorRefusalKind.None)
        {
            return (noProfiles, []);
        }

        var roots = target.Counted(await target.Instance.ReadRootFoldersAsync(ct).ConfigureAwait(false));
        if (Refusal.OfRead(roots) is var noRoots and not MonitorRefusalKind.None)
        {
            return (noRoots, []);
        }

        var rootFolders = roots.Value ?? [];
        return (RunWide(profiles.Value, rootFolders, target.ChosenProfile), rootFolders);
    }

    // A chosen profile the instance no longer has is refused rather than replaced by the first one
    // offered: another profile can download the wrong quality with nothing to show it.
    internal static Resolved<AddDefaults> RunWide(
        OfferedQualityProfiles? profiles, IReadOnlyList<OfferedRootFolder> rootFolders, ChosenQualityProfile? chosen)
    {
        if (profiles is not { First: { } firstProfile })
        {
            return MonitorRefusalKind.NoQualityProfile;
        }

        if (OfferedRootFolder.FirstAvailable(rootFolders) is not { } rootFolder)
        {
            return MonitorRefusalKind.NoRootFolder;
        }

        if (chosen is not null && !profiles.Offered.Any(held => held.Id == chosen.Id))
        {
            return new Refusal(MonitorRefusalKind.ChosenQualityProfileGone, chosen.Name);
        }

        return new AddDefaults(chosen?.Id ?? firstProfile.Id, rootFolder);
    }

    // The files are counted as System. Cove's per-principal query filters answer a reader with the rows
    // that reader can see, so a count taken as the caller would report an entity that holds files as
    // holding none, and the add would go to the wrong root with no error.
    //
    // The library root that Whisparr does not reach is recorded, because the settings page asks for a
    // folder's path, or for a scanned video in it, only where a check or an add needed the folder.
    private static Task<Resolved<AddDefaults>> ForRequestAsync(
        IExtensionServiceScopeFactory scopes,
        WhisparrTarget target,
        Func<EntityFiles, IQueryable<VideoFile>> filesOf,
        CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(
            scopes,
            async services =>
            {
                var (defaults, notReached) = await services.GetRequiredService<AddDefaultsResolver>()
                    .ComposeAsync(target, filesOf(services.GetRequiredService<EntityFiles>()), ct)
                    .ConfigureAwait(false);
                if (notReached is not null)
                {
                    await services.GetRequiredService<OutboundRefusals>().RecordAsync([notReached])
                        .ConfigureAwait(false);
                }

                return defaults;
            });

    private async Task<(Resolved<AddDefaults> Defaults, FolderAddressRefusal? NotReached)> ComposeAsync(
        WhisparrTarget target, IQueryable<VideoFile> toAdd, CancellationToken ct)
    {
        var (runWide, rootFolders) = await ReadRunWideAsync(target, ct).ConfigureAwait(false);
        return runWide.Value is { } defaults
            ? await roots.ComposeAsync(target.Instance, toAdd, defaults, rootFolders, ct).ConfigureAwait(false)
            : (runWide, null);
    }
}
