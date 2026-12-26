using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The address and the key are read off the one binding, and Instance is the client bound to
    // that same binding. SourceRead is the read of the metadata source that instance identifies scenes
    // by, taken once when the target is resolved. Source is null where it named none: a verb resolving
    // an identity refuses on it rather than guessing a namespace.
    // PageAddress is where the Open in Whisparr links are built.
    // Unanswered counts the contained requests sent through this target.
    private sealed record MonitoringTarget(
        WhisparrBinding Binding,
        WhisparrInstance Instance,
        WhisparrAnswer<MetadataSource?> SourceRead,
        Uri PageAddress)
    {
        internal MetadataSource? Source => SourceRead.Value;

        // The quality profile the reader chose in this Whisparr, as it was stored when the target was
        // resolved. Null where none was chosen in it.
        internal ChosenQualityProfile? ChosenProfile { get; init; }

        internal UnansweredRequests Unanswered { get; } = new();

        // Why a verb refuses where Source is null.
        internal MonitorRefusalKind SourceRefusal
            => SourceRead.Taken ? MonitorRefusalKind.MetadataSourceNotRead : Refusal.OfRead(SourceRead);

        internal TAnswer Counted<TAnswer>(TAnswer answer)
            where TAnswer : WhisparrAnswer
        {
            if (answer.Outcome is WhisparrOutcome.NoAnswer)
            {
                Unanswered.NotAnswered();
            }
            else
            {
                Unanswered.Answered();
            }

            return answer;
        }

        // For a list of what the instance holds. One it refused to answer, or that cannot be read, stops
        // a run as an answer that did not arrive does.
        internal WhisparrAnswer<T> CountedWhereRead<T>(WhisparrAnswer<T> answer)
        {
            if (answer.Value is null)
            {
                Unanswered.NotAnswered();
            }
            else
            {
                Unanswered.Answered();
            }

            return answer;
        }
    }

    // The identity a verb names the entity by, in the target's source. A target whose source was not
    // read answers why, which every verb already reports.
    private static async Task<Monitoring.IdentityResolution> IdentityOfAsync(
        EntityIdentityPort identities,
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        CancellationToken ct)
        => target.Source is { } source
            ? await identities.ResolveAsync(kind, coveId, source, ct).ConfigureAwait(false)
            : new Monitoring.IdentityResolution(null, target.SourceRefusal);

    // Records refusals only: a root that agreed is cleared by the next setup reading. Written outside
    // the run's own cancellation, because what a run established about a root holds whether or not
    // the run finished.
    private static async Task RecordRootReadingsAsync(
        IExtensionServiceScopeFactory scopes,
        IReadOnlyList<FolderAddressRefusal>? refused)
    {
        if (refused is not { Count: > 0 })
        {
            return;
        }

        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;

        await OutboundRefusalProjector.RecordAsync(
            services.GetRequiredService<OptionsWriteGate>(),
            services.GetRequiredService<OptionsStore>(),
            refused,
            addressed: null,
            CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<MonitoringTarget?> ResolveTargetAsync(
        WhisparrAccess whisparr,
        CancellationToken ct)
    {
        var (options, credentials, instances, _, _, _) = whisparr;

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var binding = await OutboundPair.BindingAsync(credentials, ct).ConfigureAwait(false);
        if (binding is null)
        {
            return null;
        }

        if (whisparr.CheckedAddress is { } checkedAddress
            && !ConnectionTester.IsSameAddress(checkedAddress, binding.BaseAddress.ToString()))
        {
            throw new ConnectionChangedException();
        }

        var source = await whisparr.SourceAsync(binding, ct).ConfigureAwait(false);
        return new MonitoringTarget(
            binding,
            instances(binding),
            source,
            WhisparrWebPage.AddressFor(stored.WhisparrWebAddress, binding))
        {
            ChosenProfile = SettingsProjector.ChosenAt(stored.Connection, binding.BaseAddress.ToString()),
        };
    }

    private static Func<EntityFolderPort, string, bool, CancellationToken, Task<int>> FilesOfEntity(
        WhisparrEntityKind kind, int coveId)
        => (files, coveRoot, ignoreCase, ct)
            => files.FilesUnderAsync(kind, coveId, coveRoot, ignoreCase, ct);

    private static Func<EntityFolderPort, string, bool, CancellationToken, Task<int>> FilesOfVideo(
        int videoId)
        => (files, coveRoot, ignoreCase, ct)
            => files.VideoFilesUnderAsync(videoId, coveRoot, ignoreCase, ct);

    // The count is taken inside a System scope. Cove's per-principal query filters answer a reader
    // with the rows that reader can see, so a count taken as the caller would report an entity that
    // holds files as holding none, and the add would go to the wrong root with no error.
    // The refusals are recorded because the settings page asks for a folder's path, or for a scanned
    // video in it, only where a check or an add needed the folder.
    private static Func<AddDefaults, IReadOnlyList<OfferedRootFolder>, CancellationToken, Task<AddDefaultsResolution>>
        EntityRootThrough(
            IExtensionServiceScopeFactory scopes,
            MonitoringTarget target,
            Func<EntityFolderPort, string, bool, CancellationToken, Task<int>> countUnder)
        => async (runWide, rootFolders, ct) =>
        {
            var readings = new List<AddressedFolder>();
            var composed = await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => ComposeWithEntityRootAsync(
                    services, target, countUnder, runWide, rootFolders, readings.Add, ct))
                .ConfigureAwait(false);

            await RecordRootReadingsAsync(
                scopes,
                [.. readings
                    .Where(reading => reading.Refusal is not null)
                    .Select(reading => new FolderAddressRefusal(
                        reading.CoveRoot, reading.Refusal!.Value, reading.Tried))])
                .ConfigureAwait(false);

            return composed;
        };

    private static Func<AddDefaults, IReadOnlyList<OfferedRootFolder>, CancellationToken, Task<AddDefaultsResolution>>
        EntityRootIn(
            IServiceProvider services,
            MonitoringTarget target,
            Func<EntityFolderPort, string, bool, CancellationToken, Task<int>> countUnder)
        => (runWide, rootFolders, ct) =>
            ComposeWithEntityRootAsync(
                services, target, countUnder, runWide, rootFolders, observe: null, ct);

    // observe is null where nothing files the root readings this composition takes, which is every
    // background run composing through EntityRootIn. An add-all-missing run's roots were read and
    // filed when the route enqueued it, and a bulk monitor files what its own linking pass reads. A
    // selection's run and a whole-catalogue run file none.
    private static Task<AddDefaultsResolution> ComposeWithEntityRootAsync(
        IServiceProvider services,
        MonitoringTarget target,
        Func<EntityFolderPort, string, bool, CancellationToken, Task<int>> countUnder,
        AddDefaults runWide,
        IReadOnlyList<OfferedRootFolder> rootFolders,
        Action<AddressedFolder>? observe,
        CancellationToken ct)
    {
        var files = services.GetRequiredService<EntityFolderPort>();
        var agreedRoot = AgreedRootThrough(
            target, services.GetRequiredService<FolderAddressPort>());

        return EntityRootStep.ComposeAsync(
            runWide,
            rootFolders,
            services.GetRequiredService<CoveLibraryPort>().ReadLibraryRoots(),
            (folder, ignoreCase, countCt) => countUnder(files, folder, ignoreCase, countCt),
            observe is null
                ? agreedRoot
                : async (coveRoot, addressCt) =>
                {
                    var addressed = await agreedRoot(coveRoot, addressCt).ConfigureAwait(false);
                    observe(addressed);
                    return addressed;
                },
            ct);
    }

    // What an add names, with its root taken from the files of what is being added.
    private static async Task<AddDefaultsResolution> ReadAddDefaultsAsync(
        MonitoringTarget target,
        Func<AddDefaults, IReadOnlyList<OfferedRootFolder>, CancellationToken, Task<AddDefaultsResolution>> composeAdd,
        CancellationToken ct)
    {
        var (runWide, rootFolders) = await ReadRunWideAddAsync(target, ct).ConfigureAwait(false);

        return runWide.Defaults is { } defaults
            ? await composeAdd(defaults, rootFolders, ct).ConfigureAwait(false)
            : runWide;
    }

    // The profile and the root an add names are the instance's own, read rather than assumed: an add
    // naming either one the instance does not hold is refused by it. An answer that is not a success
    // lists nothing, so it is refused as itself and not as an instance that offers none.
    private static async Task<(AddDefaultsResolution RunWide, IReadOnlyList<OfferedRootFolder> RootFolders)>
        ReadRunWideAddAsync(MonitoringTarget target, CancellationToken ct)
    {
        var profiles = target.Counted(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false));
        if (Refusal.OfRead(profiles) is var noProfiles and not MonitorRefusalKind.None)
        {
            return (AddDefaultsResolution.Refused(noProfiles), []);
        }

        var roots = target.Counted(await target.Instance.ReadRootFoldersAsync(ct).ConfigureAwait(false));
        if (Refusal.OfRead(roots) is var noRoots and not MonitorRefusalKind.None)
        {
            return (AddDefaultsResolution.Refused(noRoots), []);
        }

        var rootFolders = roots.Value ?? [];
        return (AddDefaultsProjector.From(profiles.Value, rootFolders, target.ChosenProfile), rootFolders);
    }

    private static Func<string, CancellationToken, Task<AddressedFolder>> AgreedRootThrough(
        MonitoringTarget target, FolderAddressPort addressing)
    {
        var aimed = new FolderAddressTarget(target.Binding, target.Instance);

        return (coveRoot, ct) => addressing.AgreedRootAsync(aimed, coveRoot, ct);
    }
}
