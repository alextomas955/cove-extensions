using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSyncLibraryEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(SyncPreviewRoute,
            (ICurrentPrincipalAccessor principal, BackgroundWork work,
             WhisparrAccess whisparr,
             CancellationToken ct)
                => EnqueueSyncPreviewAsync(
                    principal, work, whisparr, ct))
            .WithName("WhisparrSyncStartSyncPreview")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapGet(SyncPreviewRoute,
            (ICurrentPrincipalAccessor principal, IJobService jobs, SyncPreviewCache counts,
             WhisparrAccess whisparr,
             CancellationToken ct)
                => ReadSyncPreviewAsync(
                    principal, jobs, counts, whisparr, ct))
            .WithName("WhisparrSyncGetSyncPreview")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPost(SyncRunRoute,
            (SyncRunRequest? request, ICurrentPrincipalAccessor principal, BackgroundWork work, WhisparrAccess whisparr, CancellationToken ct)
                => EnqueueSyncRunAsync(
                    request, principal, work, whisparr, ct))
            .WithName("WhisparrSyncStartSyncRun")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // One literal, so the route's in-flight derivation and the type the host enqueues cannot drift
    // apart.
    internal const string SyncLibraryJobId = "sync-library";

    // Enqueued non-exclusive. The count creates nothing and changes nothing, and it must not queue
    // behind an unrelated run this extension made exclusive.
    internal async Task<Results<Ok<SyncEnqueued>, ForbiddenProblem>> EnqueueSyncPreviewAsync(
        ICurrentPrincipalAccessor principal,
        BackgroundWork work,
        WhisparrAccess whisparr,
        CancellationToken ct)
    {
        var (jobs, scopes) = work;

        // Checked in the handler, because the route's own declaration enforces nothing on a minimal
        // API.
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(jobs);

        var refused = await SyncRefusalFor(whisparr, ct).ConfigureAwait(false);
        if (refused is not SyncRefusalKind.None)
        {
            return TypedResults.Ok(new SyncEnqueued(null, refused));
        }

        var started = jobs.Enqueue(
            OwnJobTypePrefix + SyncPreviewJob.JobId,
            $"[{Name}] Count what a library sync would offer",
            (progress, runCt) => RunSyncPreviewAsync(scopes, progress, runCt),
            exclusive: false);

        return TypedResults.Ok(new SyncEnqueued(started, SyncRefusalKind.None));
    }

    // Whether a run is in flight is derived from the host's own job list rather than from a stored
    // flag, so it answers false the moment the run ends.
    internal async Task<Results<Ok<SyncPreviewRead>, ForbiddenProblem>> ReadSyncPreviewAsync(
        ICurrentPrincipalAccessor principal,
        IJobService jobs,
        SyncPreviewCache counts,
        WhisparrAccess whisparr,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(whisparr);

        var running = SyncRunIsInFlight(jobs);
        if (await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false)
            is not { } binding)
        {
            return TypedResults.Ok(
                new SyncPreviewRead(null, SyncRefusalKind.NoInstanceConnected, running));
        }

        return TypedResults.Ok(
            new SyncPreviewRead(counts.Held(binding.Instance), SyncRefusalKind.None, running));
    }

    // What the count compares against is resolved at run start: the connected instance is a setting
    // a person can change while a run is queued. The summary is the last progress call, the host
    // writing its own unit line over JobInfo.Summary for a run declaring units.
    private async Task RunSyncPreviewAsync(
        IServiceScopeFactory scopes, CoreJobProgress progress, CancellationToken ct)
    {
        var counted = await SyncPreviewJob.RunAsync(scopes, AimAsync, _log, ct).ConfigureAwait(false);
        if (counted is null)
        {
            return;
        }

        progress.SetSummary(SyncPreviewJob.SummaryOf(counted));
        ct.ThrowIfCancellationRequested();

        static async Task<SyncPreviewAiming?> AimAsync(IServiceProvider services, CancellationToken runCt)
        {
            var target = await ResolveTargetAsync(
                    services.GetRequiredService<WhisparrAccess>(),
                    runCt)
                .ConfigureAwait(false);

            if (target is null)
            {
                return null;
            }

            return target.Source is { } source
                ? new SyncPreviewAiming(
                    target.Binding.Instance, source, target.Instance.ReadHeldSceneCardsAsync)
                : throw new InvalidOperationException(SourceNotRead);
        }
    }

    // Non-exclusive: a run lasts as long as the library is large and would hold the reader's own
    // scans and refreshes behind it. A second is refused while the first is pending or running,
    // read from the host's job list, which answers false the moment a run ends and empties on a
    // restart.
    internal async Task<Results<Ok<SyncEnqueued>, ForbiddenProblem>> EnqueueSyncRunAsync(
        SyncRunRequest? request,
        ICurrentPrincipalAccessor principal,
        BackgroundWork work,
        WhisparrAccess whisparr,
        CancellationToken ct)
    {
        var (jobs, scopes) = work;

        // Checked in the handler, because the route's own declaration enforces nothing on a minimal
        // API.
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(jobs);

        var refused = await SyncRefusalFor(whisparr, ct).ConfigureAwait(false);
        if (refused is not SyncRefusalKind.None)
        {
            return TypedResults.Ok(new SyncEnqueued(null, refused));
        }

        if (SyncRunInFlight(jobs) is { } running)
        {
            return TypedResults.Ok(new SyncEnqueued(running.Id, SyncRefusalKind.AlreadyRunning));
        }

        var parameters = SyncLibraryJob.Encode(request?.AlsoMonitor ?? false);

        var started = jobs.Enqueue(
            OwnJobTypePrefix + SyncLibraryJob.JobId,
            $"[{Name}] Offer every identified entry to Whisparr",
            (progress, runCt) => RunSyncLibraryAsync(parameters, scopes, progress, runCt),
            exclusive: false);

        return TypedResults.Ok(new SyncEnqueued(started, SyncRefusalKind.None));
    }

    // Everything the run acts through is resolved at start: the profile, the root and the connected
    // instance are each the reader's to change while a run is queued. A cancellation is rethrown
    // after the summary is written, so the host classifies the run as cancelled and the reader
    // still sees what it offered.
    private async Task RunSyncLibraryAsync(
        IReadOnlyDictionary<string, string> parameters,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        await SyncLibraryJob.RunAsync(
            SyncLibraryJob.Decode(parameters), scopes, AimAsync, progress, ct).ConfigureAwait(false);

        ct.ThrowIfCancellationRequested();

        // Scenes only: the instance creates a scene's studio and performers itself, so there is no
        // studio or performer pass, and no catalogue refresh, which is a per-entity act with no
        // single entity here.
        async Task<SyncLibraryAiming?> AimAsync(
            IServiceProvider services, SyncLibraryBatch batch, CancellationToken runCt)
        {
            var target = await ResolveTargetAsync(
                    services.GetRequiredService<WhisparrAccess>(),
                    runCt)
                .ConfigureAwait(false);

            if (target is null)
            {
                return null;
            }

            if (target.Source is not { } source)
            {
                throw new InvalidOperationException(SourceNotRead);
            }

            // Which library roots this instance can reach, worked out once per run. Asked through
            // the root overload: a root is not a folder beneath itself, so the folder overload puts
            // every root under none and the ranking collapses.
            var ranked = await RankedRootsAsync(target, services, runCt).ConfigureAwait(false);

            if (await ComposeSceneAddAsync(owningKind: null, owningId: 0, services, runCt)
                    .ConfigureAwait(false) is not { } register)
            {
                return null;
            }

            return new SyncLibraryAiming(
                source,
                (identity, placement, sceneCt) =>
                    OfferSceneAsync(register, identity, placement, sceneCt),
                MonitorFor(batch, target),
                Link: await LinkOwnedAimAsync(target, source, services, runCt)
                    .ConfigureAwait(false),
                RootOrder: ranked.Order,
                OutOfReach: ranked.OutOfReach,
                Tree: TreeFor(services, source),
                Sweep: new TreeSweepStep(
                    services.GetRequiredService<ITreeLinkPort>(),
                    services.GetRequiredService<TimeProvider>()),
                Tally: new LinkTally(),
                Relocate: RelocatingScenesThrough(target));
        }
    }

    // A count or a run that cannot tell which source the library's identifiers are compared in
    // ends rather than reading every scene as unidentified.
    private const string SourceNotRead =
        "Which metadata source Whisparr identifies scenes by could not be read, so nothing was "
            + "compared.";

    // The add's own refusal is what tells a scene the instance already holds from one it declines.
    private static async Task<SyncRegistration> OfferSceneAsync(
        Func<string, EntityPlacement, CancellationToken, Task<WhisparrResponse?>> register,
        string identity,
        EntityPlacement placement,
        CancellationToken ct)
        => SyncRegistration.Offered(
            await register(identity, placement, ct).ConfigureAwait(false));

    // Resolved out of the run's elevated services, and one step per run: it remembers which library
    // roots it has already written the host's ignore file at, so a run over a library of scenes
    // writes one per root rather than one per scene.
    private static TreeAiming TreeFor(IServiceProvider services, MetadataSource source)
    {
        var identities = services.GetRequiredService<ILibrarySceneIdentityPort>();
        var links = services.GetRequiredService<ITreeLinkPort>();

        return new TreeAiming(
            services.GetRequiredService<ICoveLibraryPort>().LibraryRoots,
            new TreeReconcileStep(links),
            links,
            (remoteId, coveRoot, ct) =>
                identities.SceneFilePathsUnder(remoteId, source, coveRoot, ct));
    }

    // One read of the scene the instance already holds, then the move. The read is what carries the
    // folder the instance records it at, which no add answers: an add for a scene already held is
    // refused and says nothing about where it sits.
    private Func<string, EntityPlacement, CancellationToken, Task<TreeRelocation>>
        RelocatingScenesThrough(MonitoringTarget target)
        => async (remoteId, intended, ct) =>
        {
            var held = await ContainedAsync(
                () => target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct),
                target,
                _log,
                ct).ConfigureAwait(false);

            if (held is null || SceneStatusPort.ReadRow(held) is not { InstanceId: { } sceneId } row)
            {
                return TreeRelocation.NothingToCompare;
            }

            return await TreeRelocationStep.RelocateAsync(
                row.Path,
                intended,
                (root, folder, moveCt) => ContainedAsync(
                    () => target.Instance.MoveEntityFolderAsync(sceneId, root, folder, moveCt),
                    target,
                    _log,
                    moveCt),
                ct).ConfigureAwait(false);
        };

    // Reachable roots first, then the rest, one probe each: a root it cannot reach refuses every
    // folder under it, so asking per folder costs a request apiece to learn what the root already
    // said.
    private static async Task<(IReadOnlyList<string> Order, IReadOnlyList<string> OutOfReach)>
        RankedRootsAsync(MonitoringTarget target, IServiceProvider services, CancellationToken ct)
    {
        var agreed = AgreedRootThrough(target, services.GetRequiredService<IFolderAddressPort>());
        var reachable = new List<string>();
        var outOfReach = new List<string>();

        foreach (var root in services.GetRequiredService<ICoveLibraryPort>().LibraryRoots)
        {
            var addressed = await agreed(root, ct).ConfigureAwait(false);
            (addressed.InstancePath is null ? outOfReach : reachable).Add(root);
        }

        return ([.. reachable, .. outOfReach], outOfReach);
    }

    // Pairs one folder's files with the instance ids the run registered, by name. The instance
    // parses a studio and a date out of a file name to decide which scene it is, so a library whose
    // names it cannot parse gets nothing attached however certainly the library knows; this hands
    // it the answer. One read per folder, one row per identified file in it.
    private static Func<string, IReadOnlyDictionary<string, RegisteredScene>, CancellationToken,
        Task<IReadOnlyDictionary<string, RegisteredScene>>> IdentifyingFilesIn(
            IServiceProvider services, MetadataSource source)
    {
        var identities = services.GetRequiredService<ILibrarySceneIdentityPort>();

        return async (folder, registered, ct) =>
        {
            if (registered.Count == 0)
            {
                return registered;
            }

            var byName = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
            await foreach (var carried in identities
                .FileIdentitiesIn(folder, source, ct)
                .WithCancellation(ct)
                .ConfigureAwait(false))
            {
                if (registered.TryGetValue(carried.RemoteId, out var scene))
                {
                    byName[carried.FileName] = scene;
                }
            }

            return byName;
        };
    }

    private async Task<ReflectOwnedAim> LinkOwnedAimAsync(
        MonitoringTarget target, MetadataSource source, IServiceProvider services, CancellationToken ct)
    {
        var decision = await ReflectOwnedDecisionAsync(target, ct).ConfigureAwait(false);

        return decision.Act
            ? new ReflectOwnedAim(
                AimedAt(target, services) with
                {
                    Identify = IdentifyingFilesIn(services, source),
                    ReadFile = (file, readCt) => ContainedAsync(
                        () => target.Instance.ReadFileAsync(file, readCt), target, _log, readCt),
                },
                null)
            : new ReflectOwnedAim(null, decision.Reason);
    }

    private static Func<string, CancellationToken, Task<AddressedFolder>> AgreedRootThrough(
        MonitoringTarget target, IFolderAddressPort addressing)
    {
        var aimed = new FolderAddressTarget(target.Binding, target.Instance);

        return (coveRoot, ct) => addressing.AgreedRootAsync(aimed, coveRoot, ct);
    }

    // Null unless the reader asked, so monitoring costs only where it was asked for. One request at
    // a time: the instance's command queue is the shared resource.
    private Func<string, SyncRegistration, CancellationToken, Task<SceneMonitorTally>>? MonitorFor(
        SyncLibraryBatch batch, MonitoringTarget target)
        => batch.AlsoMonitor
            ? async (identity, offered, ct) => SceneMonitorTally.For(
                await MonitorOfferedSceneAsync(target, identity, offered, ct).ConfigureAwait(false))
            : null;

    // The flag is set by the instance's own numeric scene id, which this product does not hold:
    // taken off an accepted add's answer, or off one read of a scene it already held.
    private async Task<WhisparrResponse?> MonitorOfferedSceneAsync(
        MonitoringTarget target,
        string identity,
        SyncRegistration offered,
        CancellationToken ct)
    {
        var sceneId = offered.InstanceId;

        if (sceneId is null)
        {
            var held = await ContainedAsync(
                () => target.Instance.ReadSceneByRemoteIdAsync(identity, ct),
                target,
                _log,
                ct).ConfigureAwait(false);
            sceneId = held is null ? null : SceneStatusPort.ReadRow(held).InstanceId;
        }

        // No id is no flag to set. Answering nothing counts it as not monitored, which is the
        // reading that claims less rather than more.
        return sceneId is { } named
            ? await ContainedAsync(
                () => target.Instance.SetSceneMonitoredAsync(
                    named,
                    monitored: true,
                    ct),
                target,
                _log,
                ct).ConfigureAwait(false)
            : null;
    }

    private bool SyncRunIsInFlight(IJobService jobs) => SyncRunInFlight(jobs) is not null;

    private JobInfo? SyncRunInFlight(IJobService jobs)
        => jobs.GetAllJobs().FirstOrDefault(job =>
            string.Equals(
                job.Type, OwnJobTypePrefix + SyncLibraryJobId, StringComparison.Ordinal)
            && job.Status is JobStatus.Pending or JobStatus.Running);

    private static async Task<SyncRefusalKind> SyncRefusalFor(
        WhisparrAccess whisparr,
        CancellationToken ct)
        => await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false) is null
            ? SyncRefusalKind.NoInstanceConnected
            : SyncRefusalKind.None;
}
