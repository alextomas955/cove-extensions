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
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

// The quality profile and the root folder an add names, read from Whisparr. An empty or unreadable
// list of either refuses before anything is sent: Whisparr refuses a quality profile id of zero,
// and a fresh Whisparr has no root folder.
internal sealed class AddDefaultsResolver(
    EntityFiles files, EntityRoot roots, FolderAddressPort addressing, LibraryRoots libraryRoots)
{
    internal static Task<Resolved<AddDefaults>> ForEntityInRequestAsync(
        IExtensionServiceScopeFactory scopes, WhisparrTarget target, MonitoredEntity entity, CancellationToken ct)
        => ForRequestAsync(scopes, target, held => held.FilesOf(entity.Kind, entity.CoveId), ct);

    internal static Task<Resolved<AddDefaults>> ForVideoInRequestAsync(
        IExtensionServiceScopeFactory scopes, WhisparrTarget target, int videoId, CancellationToken ct)
        => ForRequestAsync(scopes, target, held => held.FilesOf(videoId), ct);

    // For a run, whose services are System already. It records no library root that Whisparr does
    // not reach, because the route or the linking pass records those.
    internal async Task<Resolved<AddDefaults>> ForEntityInRunAsync(
        WhisparrTarget target, MonitoredEntity entity, CancellationToken ct)
        => (await ComposeAsync(target, files.FilesOf(entity.Kind, entity.CoveId), ct).ConfigureAwait(false))
            .Defaults;

    // An answer that is not a success is refused as itself, not as a Whisparr that offers none.
    //
    // The library paths are read as System, as the files of an entity are.
    internal async Task<(Resolved<AddDefaults> Defaults, IReadOnlyList<OfferedRootFolder> RootFolders)>
        ReadRunWideAsync(WhisparrTarget target, CancellationToken ct)
    {
        var profiles = target.Counted(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false));
        if (Refusal.OfRead(profiles) is var noProfiles and not RefusalKind.None)
        {
            return (noProfiles, []);
        }

        var offered = target.Counted(await target.Instance.ReadRootFoldersAsync(ct).ConfigureAwait(false));
        if (Refusal.OfRead(offered) is var noRoots and not RefusalKind.None)
        {
            return (noRoots, []);
        }

        var rootFolders = offered.Value ?? [];
        IReadOnlyList<OfferedRootFolder> forAdds = rootFolders.Count == 0
            ? []
            : RootFolderMatch.ForAdds(RootFolderMatch.Of(
                rootFolders,
                await addressing.AgreedRootsAsync(target.Instance, libraryRoots.Read(), ct).ConfigureAwait(false)));
        return (RunWide(profiles.Value, rootFolders, forAdds, target.ChosenProfile), rootFolders);
    }

    // A chosen profile Whisparr no longer has is refused and not replaced by another, which could
    // download the wrong quality with nothing to show it. A root folder that Cove does not hold is refused
    // for the same reason: Cove would never find the download.
    internal static Resolved<AddDefaults> RunWide(
        OfferedQualityProfiles? profiles,
        IReadOnlyList<OfferedRootFolder> rootFolders,
        IReadOnlyList<OfferedRootFolder> forAdds,
        ChosenQualityProfile? chosen)
    {
        if (profiles is not { First: { } firstProfile })
        {
            return RefusalKind.NoQualityProfile;
        }

        if (OfferedRootFolder.FirstAvailable(forAdds) is not { } rootFolder)
        {
            return rootFolders.Count == 0 ? RefusalKind.NoRootFolder : RefusalKind.NoAgreedRootForThisEntity;
        }

        if (chosen is not null && !profiles.Offered.Any(held => held.Id == chosen.Id))
        {
            return new Refusal(RefusalKind.ChosenQualityProfileGone, chosen.Name);
        }

        return new AddDefaults(chosen?.Id ?? firstProfile.Id, rootFolder);
    }

    // The files are counted as System. Cove filters rows by the caller, so a count taken as the
    // caller could report an entity that holds files as holding none, and the add would go to the
    // wrong root with no error.
    //
    // A library root Whisparr does not reach is recorded, because the settings page asks for a
    // folder's path only where a check or an add needed the folder.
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
