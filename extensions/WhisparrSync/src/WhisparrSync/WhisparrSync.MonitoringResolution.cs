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
    // identity refuses on it rather than guessing a namespace.
    private sealed record MonitoringTarget(
        WhisparrBinding Binding,
        IWhisparrClient Instance,
        MonitorScope DefaultMonitorScope,
        MetadataSource? Source);

    // Whisparr keeps studios and performers and no tag, so a tag is refused at the route before any
    // of the verbs below can be reached for one.
    private static bool MonitorsKind(WhisparrEntityKind kind)
        => kind is WhisparrEntityKind.Studio or WhisparrEntityKind.Performer;

    // The identity a verb names the entity by, in the target's source. A target whose source was not
    // read answers that the instance could not be asked, which every verb already reports.
    private static async Task<Monitoring.IdentityResolution> IdentityOfAsync(
        IEntityIdentityPort identities,
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        CancellationToken ct)
        => target.Source is { } source
            ? await identities.ResolveAsync(kind, coveId, source, ct).ConfigureAwait(false)
            : new Monitoring.IdentityResolution(null, MonitorRefusalKind.InstanceRefused);

    // Written outside the run's own cancellation. What a run established about a root holds whether
    // or not the run finished.
    private static async Task RecordRootReadingsAsync(
        IServiceScopeFactory scopes,
        IReadOnlyList<FolderAddressRefusal>? refused,
        IReadOnlyList<string>? addressed)
    {
        if (refused is not { Count: > 0 } && addressed is not { Count: > 0 })
        {
            return;
        }

        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;

        await services.GetRequiredService<OptionsWriteGate>().MutateAsync(
            services.GetRequiredService<OptionsStore>(),
            stored => stored with
            {
                InstanceSettings = stored.InstanceSettings with
                {
                    OutboundRefusals = OutboundRefusalProjector.Fold(
                        stored.InstanceSettings.OutboundRefusals, refused, addressed),
                },
            },
            CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<MonitoringTarget?> ResolveTargetAsync(
        WhisparrAccess whisparr,
        CancellationToken ct)
    {
        var (options, credentials, instances, _) = whisparr;

        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(instances);

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var binding = await OutboundPair.BindingAsync(credentials, ct).ConfigureAwait(false);

        return binding is null
            ? null
            : new MonitoringTarget(
                binding,
                instances.Bound(binding),
                stored.DefaultMonitorScope,
                await whisparr.Sources.ReadAsync(instances, binding, ct).ConfigureAwait(false));
    }

    private sealed record KindActing(
        HeldActing Held,
        Func<AddDefaults, CancellationToken, Task<WhisparrResponse>> AddMonitored);

    // SetScope is null for a kind that expresses no scope, so a scope cannot reach one at all.
    private sealed record HeldActing(
        Func<CancellationToken, Task<WhisparrResponse>> ReadEntity,
        Func<int, bool, CancellationToken, Task<WhisparrResponse>> SetMonitored,
        Func<int, MonitorScope, CancellationToken, Task<WhisparrResponse>>? SetScope);

    private static KindActing StudioActingOn(
        IWhisparrClient acting, string foreignId, MonitorScope scope)
        => new(
            StudioHeldOn(acting, foreignId),
            (defaults, addCt) => acting.AddMonitoredStudioAsync(foreignId, scope, defaults, addCt));

    private static KindActing PerformerActingOn(IWhisparrClient acting, string foreignId)
        => new(
            PerformerHeldOn(acting, foreignId),
            (defaults, addCt) => acting.AddMonitoredPerformerAsync(foreignId, defaults, addCt));

    private static HeldActing StudioHeldOn(IWhisparrClient acting, string foreignId)
        => new(
            readCt => acting.ReadStudioAsync(foreignId, readCt),
            (entityId, monitored, flipCt) => acting.SetStudioMonitoredAsync(
                entityId, monitored, flipCt),
            (entityId, scope, scopeCt) => acting.SetStudioScopeAsync(entityId, scope, scopeCt));

    private static HeldActing PerformerHeldOn(IWhisparrClient acting, string foreignId)
        => new(
            readCt => acting.ReadPerformerAsync(foreignId, readCt),
            (entityId, monitored, flipCt) => acting.SetPerformerMonitoredAsync(
                entityId, monitored, flipCt),
            SetScope: null);

    private static Func<IEntityFolderPort, string, CancellationToken, Task<int>> FilesOfEntity(
        WhisparrEntityKind kind, int coveId)
        => (files, coveRoot, ct) => files.FilesUnderAsync(kind, coveId, coveRoot, ct);

    private static Func<IEntityFolderPort, string, CancellationToken, Task<int>> FilesOfVideo(
        int videoId)
        => (files, coveRoot, ct) => files.VideoFilesUnderAsync(videoId, coveRoot, ct);

    // The count is taken inside a System scope. Cove's per-principal query filters answer a reader
    // with the rows that reader can see, so a count taken as the caller would report an entity that
    // holds files as holding none, and the add would go to the wrong root with no error.
    // The readings are recorded because the settings page offers a root only once a reading exists
    // for it, and the refusal tells the reader to state that folder's path there.
    private static Func<AddDefaults, CancellationToken, Task<EntityAddDefaultsResolution>>
        EntityRootThrough(
            IServiceScopeFactory scopes,
            MonitoringTarget target,
            Func<IEntityFolderPort, string, CancellationToken, Task<int>> countUnder)
        => async (runWide, ct) =>
        {
            var readings = new List<AddressedFolder>();
            var composed = await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => ComposeWithEntityRootAsync(
                    services, target, countUnder, runWide, readings.Add, ct))
                .ConfigureAwait(false);

            await RecordRootReadingsAsync(
                scopes,
                [.. readings
                    .Where(reading => reading.Refusal is not null)
                    .Select(reading => new FolderAddressRefusal(
                        reading.CoveRoot, reading.Refusal!.Value, reading.Tried))],
                [.. readings
                    .Where(reading => reading.Refusal is null)
                    .Select(reading => reading.CoveRoot)])
                .ConfigureAwait(false);

            return composed;
        };

    private static Func<AddDefaults, CancellationToken, Task<EntityAddDefaultsResolution>>
        EntityRootIn(
            IServiceProvider services,
            MonitoringTarget target,
            Func<IEntityFolderPort, string, CancellationToken, Task<int>> countUnder)
        => (runWide, ct) =>
            ComposeWithEntityRootAsync(services, target, countUnder, runWide, observe: null, ct);

    // observe is null where the caller records the root readings itself, as a run does from its own
    // loop over the roots.
    private static Task<EntityAddDefaultsResolution> ComposeWithEntityRootAsync(
        IServiceProvider services,
        MonitoringTarget target,
        Func<IEntityFolderPort, string, CancellationToken, Task<int>> countUnder,
        AddDefaults runWide,
        Action<AddressedFolder>? observe,
        CancellationToken ct)
    {
        var files = services.GetRequiredService<IEntityFolderPort>();
        var agreedRoot = AgreedRootThrough(
            target, services.GetRequiredService<IFolderAddressPort>());

        return EntityAddDefaults.ComposeAsync(
            runWide,
            services.GetRequiredService<ICoveLibraryPort>().LibraryRoots,
            (coveRoot, countCt) => countUnder(files, coveRoot, countCt),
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

    // The profile and the root an add names are the instance's own, read rather than assumed: an add
    // naming either one the instance does not hold is refused by it. Null where either read did not
    // arrive. A caller passing no composeAdd keeps the run-wide root.
    private static async Task<EntityAddDefaultsResolution?> ReadAddDefaultsAsync(
        MonitoringTarget target,
        ILogger log,
        Func<AddDefaults, CancellationToken, Task<EntityAddDefaultsResolution>>? composeAdd,
        CancellationToken ct)
    {
        var profiles = await ContainedAsync(
            () => target.Instance.ReadQualityProfilesAsync(ct), target, log, ct).ConfigureAwait(false);
        var roots = profiles is null
            ? null
            : await ContainedAsync(
                () => target.Instance.ReadRootFoldersAsync(ct), target, log, ct).ConfigureAwait(false);
        if (profiles is null || roots is null)
        {
            return null;
        }

        var defaults = AddDefaultsProjector.From(profiles.Body, roots.Body);
        if (defaults.Defaults is not { } runWide)
        {
            return new EntityAddDefaultsResolution(null, defaults.Refusal);
        }

        return composeAdd is null
            ? new EntityAddDefaultsResolution(runWide, MonitorRefusalKind.None)
            : await composeAdd(runWide, ct).ConfigureAwait(false);
    }

    private static Func<string, CancellationToken, Task<WhisparrResponse>> ReadingEntity(
        WhisparrEntityKind kind, MonitoringTarget target)
        => kind switch
        {
            WhisparrEntityKind.Studio
                => (foreignId, readCt) => target.Instance.ReadStudioAsync(foreignId, readCt),
            WhisparrEntityKind.Performer
                => (foreignId, readCt) => target.Instance.ReadPerformerAsync(foreignId, readCt),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "Whisparr keeps no entity of this kind."),
        };

    private static Func<string, KindActing> ActingFor(
        WhisparrEntityKind kind, MonitoringTarget target, MonitorScope scope)
        => kind switch
        {
            WhisparrEntityKind.Studio
                => foreignId => StudioActingOn(target.Instance, foreignId, scope),
            WhisparrEntityKind.Performer
                => foreignId => PerformerActingOn(target.Instance, foreignId),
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
    // failure. A shutdown rethrows: it is not a verdict about the instance.
    // The filter names IOException as well as HttpRequestException. A body is read out of the
    // response stream, so a connection dropped part way through an answer raises the former.
    private static async Task<WhisparrResponse?> ContainedAsync(
        Func<Task<WhisparrResponse>> request,
        MonitoringTarget target,
        ILogger log,
        CancellationToken ct)
    {
        try
        {
            return await request().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception failure)
            when (failure is HttpRequestException or IOException or TaskCanceledException)
        {
            WhisparrSyncLog.MonitoringRequestContained(
                log, WhisparrSyncLog.Classify(failure), target.Binding.BaseAddress.Host);
            return null;
        }
    }
}
