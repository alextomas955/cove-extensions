using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Monitoring;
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
internal sealed class AddDefaultsResolver(
    EntityFolderPort files, FolderAddressPort addressing, CoveLibraryPort library, OptionsWriting options)
{
    // For a request. The files are counted as System. Cove's per-principal query filters answer a
    // reader with the rows that reader can see, so a count taken as the caller would report an entity
    // that holds files as holding none, and the add would go to the wrong root with no error.
    internal static Task<Resolved<AddDefaults>> ForEntityInRequestAsync(
        IExtensionServiceScopeFactory scopes, WhisparrTarget target, MonitoredEntity entity, CancellationToken ct)
        => InSystemScopeAsync(
            scopes, resolver => resolver.ForRequestAsync(target, resolver.FilesOf(entity), ct));

    internal static Task<Resolved<AddDefaults>> ForVideoInRequestAsync(
        IExtensionServiceScopeFactory scopes, WhisparrTarget target, int videoId, CancellationToken ct)
        => InSystemScopeAsync(
            scopes, resolver => resolver.ForRequestAsync(target, resolver.FilesOfVideo(videoId), ct));

    // For a run, whose services are System already. It records no folder that agreed with nothing: an
    // add-all-missing run's folders were read and recorded when the route enqueued it, and a bulk
    // monitor records what its own linking pass reads. A selection's run and a whole-catalogue run
    // record none.
    internal async Task<Resolved<AddDefaults>> ForEntityInRunAsync(
        WhisparrTarget target, MonitoredEntity entity, CancellationToken ct)
        => (await ComposeAsync(target, FilesOf(entity), ct).ConfigureAwait(false)).Defaults;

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

    private static Task<Resolved<AddDefaults>> InSystemScopeAsync(
        IExtensionServiceScopeFactory scopes, Func<AddDefaultsResolver, Task<Resolved<AddDefaults>>> resolve)
        => RunAsSystem.RunInSystemScopeAsync(
            scopes, services => resolve(services.GetRequiredService<AddDefaultsResolver>()));

    // The refusals are recorded because the settings page asks for a folder's path, or for a scanned
    // video in it, only where a check or an add needed the folder. Recorded outside the request's own
    // cancellation: what was read about a folder holds whether or not the request finished.
    private async Task<Resolved<AddDefaults>> ForRequestAsync(
        WhisparrTarget target, Func<string, bool, CancellationToken, Task<int>> countUnder, CancellationToken ct)
    {
        var (defaults, refused) = await ComposeAsync(target, countUnder, ct).ConfigureAwait(false);
        if (refused.Count > 0)
        {
            await OutboundRefusalProjector.RecordAsync(options, refused, addressed: null, CancellationToken.None)
                .ConfigureAwait(false);
        }

        return defaults;
    }

    private async Task<(Resolved<AddDefaults> Defaults, IReadOnlyList<FolderAddressRefusal> Refused)> ComposeAsync(
        WhisparrTarget target, Func<string, bool, CancellationToken, Task<int>> countUnder, CancellationToken ct)
    {
        var (runWide, rootFolders) = await ReadRunWideAsync(target, ct).ConfigureAwait(false);
        if (runWide.Value is not { } defaults)
        {
            return (runWide, []);
        }

        var refused = new List<FolderAddressRefusal>();
        var composed = await EntityRootStep.ComposeAsync(
            defaults, rootFolders, library.ReadLibraryRoots(), countUnder, AgreedRootAsync, ct).ConfigureAwait(false);
        return (composed, refused);

        async Task<AddressedFolder> AgreedRootAsync(string coveRoot, CancellationToken addressCt)
        {
            var addressed = await addressing.AgreedRootAsync(target.Instance, coveRoot, addressCt)
                .ConfigureAwait(false);
            if (addressed.Refusal is { } refusal)
            {
                refused.Add(new FolderAddressRefusal(addressed.CoveRoot, refusal, addressed.Tried));
            }

            return addressed;
        }
    }

    private Func<string, bool, CancellationToken, Task<int>> FilesOf(MonitoredEntity entity)
        => (coveRoot, ignoreCase, ct)
            => files.FilesUnderAsync(entity.Kind, entity.CoveId, coveRoot, ignoreCase, ct);

    private Func<string, bool, CancellationToken, Task<int>> FilesOfVideo(int videoId)
        => (coveRoot, ignoreCase, ct) => files.VideoFilesUnderAsync(videoId, coveRoot, ignoreCase, ct);
}
