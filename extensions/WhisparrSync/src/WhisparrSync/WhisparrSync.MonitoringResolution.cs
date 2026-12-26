using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The address and the key are read off the one binding, and Instance is the client bound to
    // that same binding. Source is the metadata source that instance identifies scenes by, read once
    // when the target is resolved, and null where the instance did not say: a verb resolving an
    // identity refuses on it rather than guessing a namespace. SourceAnswered is false where that
    // read got no answer at all, and SourceStatus is the status of an answer that named no source.
    // PageAddress is where the Open in Whisparr links are built.
    // Unanswered counts the contained requests sent through this target.
    private sealed record MonitoringTarget(
        WhisparrBinding Binding,
        IWhisparrClient Instance,
        MonitorScope DefaultMonitorScope,
        MetadataSource? Source,
        bool SourceAnswered,
        Uri PageAddress)
    {
        internal int? SourceStatus { get; init; }

        // The quality profile the reader chose in this Whisparr, as it was stored when the target was
        // resolved. Null where none was chosen in it.
        internal ChosenQualityProfile? ChosenProfile { get; init; }

        internal UnansweredRequests Unanswered { get; } = new();

        // Why a verb refuses where Source is null.
        internal MonitorRefusalKind SourceRefusal
            => (SourceAnswered, SourceStatus) switch
            {
                (false, _) => MonitorRefusalKind.DidNotReachWhisparr,
                (_, { } status) when WhisparrResponse.OutcomeOf(status) is not MonitorRefusalKind.None
                    => MonitorRefusalKind.InstanceRefused,
                _ => MonitorRefusalKind.MetadataSourceNotRead,
            };
    }

    // Whisparr keeps studios and performers and no tag, so a tag is refused at the route before any
    // of the verbs below can be reached for one.
    private static bool MonitorsKind(WhisparrEntityKind kind)
        => kind is WhisparrEntityKind.Studio or WhisparrEntityKind.Performer;

    // The identity a verb names the entity by, in the target's source. A target whose source was not
    // read answers why, which every verb already reports.
    private static async Task<Monitoring.IdentityResolution> IdentityOfAsync(
        IEntityIdentityPort identities,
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
        IServiceScopeFactory scopes,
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
            stored.DefaultMonitorScope,
            source.Source,
            source.Answered,
            WhisparrWebPage.AddressFor(stored.WhisparrWebAddress, binding))
        {
            SourceStatus = source.StatusCode,
            ChosenProfile = SettingsProjector.ChosenAt(stored.Connection, binding.BaseAddress.ToString()),
        };
    }

    private sealed record KindActing(
        HeldActing Held,
        Func<AddDefaults, CancellationToken, Task<WhisparrResponse>> AddMonitored);

    // Both scope members are null for a kind that expresses no scope, so a scope cannot reach one at all.
    private sealed record HeldActing(
        Func<CancellationToken, Task<WhisparrResponse>> ReadEntity,
        Func<int, bool, CancellationToken, Task<WhisparrResponse>> SetMonitored,
        Func<int, CancellationToken, Task<WhisparrResponse>> Track,
        Func<int, MonitorScope, CancellationToken, Task<WhisparrResponse>>? SetScope,
        Func<int, MonitorScope, CancellationToken, Task<WhisparrResponse>>? MonitorAt);

    private static HeldActing StudioHeldOn(IWhisparrClient acting, string foreignId)
        => new(
            readCt => acting.ReadStudioAsync(foreignId, readCt),
            (entityId, monitored, flipCt) => acting.SetStudioMonitoredAsync(
                entityId, monitored, flipCt),
            acting.TrackHeldStudioAsync,
            (entityId, scope, scopeCt) => acting.SetStudioScopeAsync(entityId, scope, scopeCt),
            acting.MonitorStudioAtAsync);

    private static HeldActing PerformerHeldOn(IWhisparrClient acting, string foreignId)
        => new(
            readCt => acting.ReadPerformerAsync(foreignId, readCt),
            (entityId, monitored, flipCt) => acting.SetPerformerMonitoredAsync(
                entityId, monitored, flipCt),
            acting.TrackHeldPerformerAsync,
            SetScope: null,
            MonitorAt: null);

    private static Func<IEntityFolderPort, string, bool, CancellationToken, Task<int>> FilesOfEntity(
        WhisparrEntityKind kind, int coveId)
        => (files, coveRoot, ignoreCase, ct)
            => files.FilesUnderAsync(kind, coveId, coveRoot, ignoreCase, ct);

    private static Func<IEntityFolderPort, string, bool, CancellationToken, Task<int>> FilesOfVideo(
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
            IServiceScopeFactory scopes,
            MonitoringTarget target,
            Func<IEntityFolderPort, string, bool, CancellationToken, Task<int>> countUnder)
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
            Func<IEntityFolderPort, string, bool, CancellationToken, Task<int>> countUnder)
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
        Func<IEntityFolderPort, string, bool, CancellationToken, Task<int>> countUnder,
        AddDefaults runWide,
        IReadOnlyList<OfferedRootFolder> rootFolders,
        Action<AddressedFolder>? observe,
        CancellationToken ct)
    {
        var files = services.GetRequiredService<IEntityFolderPort>();
        var agreedRoot = AgreedRootThrough(
            target, services.GetRequiredService<FolderAddressPort>());

        return EntityRootStep.ComposeAsync(
            runWide,
            rootFolders,
            services.GetRequiredService<ICoveLibraryPort>().ReadLibraryRoots(),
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
        ILogger log,
        Func<AddDefaults, IReadOnlyList<OfferedRootFolder>, CancellationToken, Task<AddDefaultsResolution>> composeAdd,
        CancellationToken ct)
    {
        var (runWide, rootFolders) = await ReadRunWideAddAsync(target, log, ct).ConfigureAwait(false);

        return runWide.Defaults is { } defaults
            ? await composeAdd(defaults, rootFolders, ct).ConfigureAwait(false)
            : runWide;
    }

    // The profile and the root an add names are the instance's own, read rather than assumed: an add
    // naming either one the instance does not hold is refused by it. An answer that is not a success
    // lists nothing, so it is refused as itself and not as an instance that offers none.
    private static async Task<(AddDefaultsResolution RunWide, IReadOnlyList<OfferedRootFolder> RootFolders)>
        ReadRunWideAddAsync(MonitoringTarget target, ILogger log, CancellationToken ct)
    {
        var profiles = await ContainedAsync(
            () => target.Instance.ReadQualityProfilesAsync(ct), target, log, ct).ConfigureAwait(false);
        if (profiles?.Outcome() is not MonitorRefusalKind.None)
        {
            return (AddDefaultsResolution.Refused(
                profiles?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr), []);
        }

        var roots = await ContainedAsync(
            () => target.Instance.ReadRootFoldersAsync(ct), target, log, ct).ConfigureAwait(false);
        if (roots?.Outcome() is not MonitorRefusalKind.None)
        {
            return (AddDefaultsResolution.Refused(
                roots?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr), []);
        }

        return (
            AddDefaultsProjector.From(profiles.Body, roots.Body, target.ChosenProfile),
            AddDefaultsProjector.RootFoldersIn(roots.Body));
    }

    private static KindActing ActingOn(
        WhisparrEntityKind kind, MonitoringTarget target, MonitorScope scope, string foreignId)
        => kind switch
        {
            WhisparrEntityKind.Studio => new(
                StudioHeldOn(target.Instance, foreignId),
                (defaults, addCt) => target.Instance.AddMonitoredStudioAsync(
                    foreignId, scope, defaults, addCt)),
            WhisparrEntityKind.Performer => new(
                PerformerHeldOn(target.Instance, foreignId),
                (defaults, addCt) => target.Instance.AddMonitoredPerformerAsync(
                    foreignId, defaults, addCt)),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "Whisparr keeps no entity of this kind."),
        };

    private static Func<string, HeldActing> HeldActingFor(
        WhisparrEntityKind kind, MonitoringTarget target)
        => kind switch
        {
            WhisparrEntityKind.Studio => foreignId => StudioHeldOn(target.Instance, foreignId),
            WhisparrEntityKind.Performer => foreignId => PerformerHeldOn(target.Instance, foreignId),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "Whisparr keeps no entity of this kind."),
        };

    // A failure is contained rather than propagated, because the route's declared results hold no
    // failure. Null stands for a request whose answer did not arrive.
    private static Task<WhisparrResponse?> ContainedAsync(
        Func<Task<WhisparrResponse>> request,
        MonitoringTarget target,
        ILogger log,
        CancellationToken ct)
        => ContainedAsync<WhisparrResponse?>(
            async () => await request().ConfigureAwait(false), target, null, log, ct);

    // A read that raised produced no whole answer, which the caller tells apart from an answer
    // through the value it passes for dropped.
    private static async Task<T> ContainedAsync<T>(
        Func<Task<T>> read,
        MonitoringTarget target,
        T dropped,
        ILogger log,
        CancellationToken ct)
    {
        try
        {
            var answered = await read().ConfigureAwait(false);
            target.Unanswered.Answered();
            return answered;
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.MonitoringRequestContained(
                log, WhisparrSyncLog.Classify(failure), target.Binding.BaseAddress.Host);
            target.Unanswered.NotAnswered();
            return dropped;
        }
    }

    private static Func<string, CancellationToken, Task<AddressedFolder>> AgreedRootThrough(
        MonitoringTarget target, FolderAddressPort addressing)
    {
        var aimed = new FolderAddressTarget(target.Binding, target.Instance);

        return (coveRoot, ct) => addressing.AgreedRootAsync(aimed, coveRoot, ct);
    }
}
