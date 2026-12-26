using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Everything the run acts through is resolved at start: the profile, the root and the connected
    // instance are each the reader's to change while a run is queued. A cancellation is rethrown
    // after the summary is written, so the host classifies the run as cancelled and the reader
    // still sees what it offered.
    private async Task RunSyncLibraryAsync(
        bool alsoMonitor,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        var target = new BatchTarget(checkedAddress);
        var linked = new LinkTally();
        var run = await SyncLibraryJob.RunAsync(scopes, AimAsync, progress, ct).ConfigureAwait(false);

        try
        {
            await EndSyncAsync(target.Resolved, run, alsoMonitor, linked, scopes, ct)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (
            ct.IsCancellationRequested && run.Outcome is SyncLibraryRunOutcome.Completed)
        {
            // Every scene was offered before the stop, so the summary does not say yet that the job
            // stopped.
            progress.SetSummary(SyncLibraryJob.SummaryOf(
                run with { Outcome = SyncLibraryRunOutcome.Cancelled }, alsoMonitor, linked));
            throw;
        }

        // Scenes only: the instance creates a scene's studio and performers itself, so there is no
        // studio or performer pass, and no catalogue refresh, which is a per-entity act with no
        // single entity here.
        //
        // A run that cannot be aimed offers no scene, so it fails with the reason and records no sync.
        async Task<SyncLibraryAiming> AimAsync(
            IServiceProvider services, CancellationToken runCt)
        {
            if (await target.OfAsync(services, runCt).ConfigureAwait(false) is not { } reached)
            {
                throw NothingAdded(MonitorRefusalKind.NotConfigured, progress);
            }

            if (reached.Source is not { } source)
            {
                throw NothingAdded(reached.SourceRefusal, progress);
            }

            // Which library roots this instance can reach, worked out once per run. Asked through
            // the root overload: a root is not a folder beneath itself, so the folder overload puts
            // every root under none and the ranking collapses.
            var ranked = await RankedRootsAsync(reached, services, runCt).ConfigureAwait(false);

            // Added unmonitored: these are scenes the library already holds. The reader's monitor
            // choice is applied afterwards, to added and already-held scenes alike.
            var (adding, _) = await ReadRunWideAddAsync(reached, _log, runCt).ConfigureAwait(false);
            if (adding.Add is not { } runWide)
            {
                throw NothingAdded(adding.Refusal, progress);
            }

            return new SyncLibraryAiming(
                source,
                runWide,
                (identity, placement, sceneCt)
                    => OfferOwnedSceneAsync(reached, runWide, identity, placement, sceneCt),
                MonitorFor(alsoMonitor, reached),
                Link: AimedAt(reached, services),
                RootOrder: ranked.Order,
                OutOfReach: ranked.OutOfReach,
                Tree: TreeFor(services, source),
                Sweep: new TreeSweepStep(
                    services.GetRequiredService<ITreeLinkPort>(),
                    services.GetRequiredService<TimeProvider>()),
                Tally: linked,
                Relocate: RelocatingScenesThrough(reached),
                IdentifyFiles: IdentifyingFilesIn(services, source),
                ReadFile: ReadingFilesThrough(reached));
        }
    }

    // A scene the instance holds is found by a lookup and sent no add. Where that lookup did not
    // answer, the add's own refusal still tells a held scene from a declined one.
    private async Task<SyncRegistration> OfferOwnedSceneAsync(
        MonitoringTarget target,
        RunWideAdd runWide,
        string identity,
        EntityPlacement? placement,
        CancellationToken ct)
    {
        target.Unanswered.ThrowIfStopped();
        if (placement is null)
        {
            return await HeldOrNotAddedAsync(target, identity, ct).ConfigureAwait(false);
        }

        if (await HeldSceneAsync(target, identity, ct).ConfigureAwait(false) is { } held)
        {
            return SyncRegistration.HeldAs(held);
        }

        // A scene no add can be composed for is sent nothing, and the rest of the library is still
        // offered.
        var defaults = runWide.For(placement);
        return defaults.Defaults is { } composeWith
            ? await AddOwnedSceneAsync(target, identity, composeWith, ct).ConfigureAwait(false)
            : SyncRegistration.NotAdded(defaults.Refusal);
    }

    // What follows the last offer: the sync is recorded, and the counts are taken again.
    private async Task EndSyncAsync(
        MonitoringTarget? reached,
        SyncLibraryRun run,
        bool alsoMonitor,
        LinkTally linked,
        IServiceScopeFactory scopes,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // Failed rather than completed, so the run does not read as a sync that reached every scene.
        if (run.Outcome is SyncLibraryRunOutcome.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (reached is { Binding: var aimedAt })
        {
            if (!run.EverySceneFailed)
            {
                await RecordLibrarySyncedAsync(scopes, aimedAt.BaseAddress.ToString(), ct)
                    .ConfigureAwait(false);
            }

            await CountAfterRunAsync(scopes, aimedAt.Instance, ct).ConfigureAwait(false);
        }

        if (run.EverySceneFailed)
        {
            // The linking half of the summary holds the reason a scene was not added.
            throw new InvalidOperationException(run.NotAdded > 0
                ? SyncLibraryJob.SummaryOf(run, alsoMonitor, linked)
                : SyncLibraryPlanner.SummaryOf(run, alsoMonitor));
        }
    }

    // Withheld where a save moved the address while the run was going: the instant describes an
    // instance the stored connection no longer names.
    private static async Task RecordLibrarySyncedAsync(
        IServiceScopeFactory scopes, string aimedAt, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var whisparr = services.GetRequiredService<WhisparrAccess>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();

        await ConnectionTester.FoldCheckingAddressAsync(
            services.GetRequiredService<OptionsWriteGate>(),
            whisparr.Options,
            whisparr.Credentials,
            aimedAt,
            (stored, stillThere) => stillThere
                ? stored with
                {
                    Connection = (stored.Connection ?? new WhisparrSyncConnection())
                        with
                    { LastLibrarySyncAtUtc = now },
                }
                : stored,
            ct).ConfigureAwait(false);
    }

    // The counts were forgotten when the run was enqueued, so they are taken again here, for a reader
    // who comes back after it ended. A count that fails leaves the run's own result standing. A
    // count that fails or is cancelled is held as a failure for the page to state.
    private async Task CountAfterRunAsync(
        IServiceScopeFactory scopes, string instance, CancellationToken ct)
    {
        try
        {
            await SyncPreviewJob.RunAsync(scopes, AimSyncPreviewAsync, ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException failure) when (!ct.IsCancellationRequested)
        {
            WhisparrSyncLog.CountAfterSyncDidNotFinish(_log, WhisparrSyncLog.Classify(failure));
            HoldFailure();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            HoldFailure();
            throw;
        }

        void HoldFailure()
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetRequiredService<SyncPreviewCache>().HoldRecountFailure(instance);
        }
    }

    // A count or a run that cannot tell which source the library's identifiers are compared in
    // ends rather than reading every scene as unidentified.
    private const string SourceNotRead = "Nothing was compared. " + RunRefusal.SourceNotRead;

    // Resolved out of the run's elevated services, and one step per run: it remembers which library
    // roots it has already written the host's ignore file at, so a run over a library of scenes
    // writes one per root rather than one per scene.
    private static TreeAiming TreeFor(IServiceProvider services, MetadataSource source)
    {
        var identities = services.GetRequiredService<ILibrarySceneIdentityPort>();
        var links = services.GetRequiredService<ITreeLinkPort>();

        return new TreeAiming(
            services.GetRequiredService<ICoveLibraryPort>().ReadLibraryRoots(),
            new TreeReconcileStep(links),
            links,
            (remoteId, coveRoot, ct) =>
                identities.SceneFilePathsUnder(remoteId, source, coveRoot, ct));
    }

    // The row the lookup answered, or one read of the scene where the add's refusal said it is held,
    // then the move. The row carries the folder the instance records the scene at, which no add
    // answers: an add for a scene already held is refused and says nothing about where it sits.
    private Func<string, SyncRegistration, EntityPlacement, CancellationToken, Task<TreeRelocation>>
        RelocatingScenesThrough(MonitoringTarget target)
    {
        var read = ReadingHeldScenesThrough(target);
        var move = MovingHeldScenesThrough(target);

        return async (remoteId, answered, intended, ct)
            => await move(
                    answered.Held ?? await read(remoteId, ct).ConfigureAwait(false), intended, ct)
                .ConfigureAwait(false);
    }

    // A read that raised or was refused answers a status nobody established, which is not the
    // instance stating it holds no entry.
    private Func<string, CancellationToken, Task<SceneOnInstance>> ReadingHeldScenesThrough(
        MonitoringTarget target)
        => async (remoteId, ct) => await ContainedAsync(
                () => target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct),
                target,
                _log,
                ct).ConfigureAwait(false) is { } held
            ? SceneRowProjector.ReadRow(held)
            : new SceneOnInstance(MissingSceneState.StatusUnknown, null);

    private Func<SceneOnInstance, EntityPlacement, CancellationToken, Task<TreeRelocation>>
        MovingHeldScenesThrough(MonitoringTarget target)
        => async (held, intended, ct) =>
        {
            if (held.InstanceId is not { } sceneId)
            {
                return TreeRelocation.NothingToCompare;
            }

            return await TreeRelocationStep.RelocateAsync(
                held.Path,
                intended,
                (root, folder, moveCt) => ContainedAsync(
                    () => target.Instance.MoveEntityFolderAsync(sceneId, root, folder, moveCt),
                    target,
                    _log,
                    moveCt),
                ct).ConfigureAwait(false);
        };

    private Func<string, CancellationToken, Task<WhisparrResponse?>> ReadingFilesThrough(
        MonitoringTarget target)
        => (path, ct) => ContainedAsync(
            () => target.Instance.ReadFileAsync(path, ct), target, _log, ct);

    // Reachable roots first, then the rest, one probe each: a root it cannot reach refuses every
    // folder under it, so asking per folder costs a request apiece to learn what the root already
    // said.
    private static async Task<(IReadOnlyList<string> Order, IReadOnlyList<string> OutOfReach)>
        RankedRootsAsync(MonitoringTarget target, IServiceProvider services, CancellationToken ct)
    {
        var agreed = AgreedRootThrough(target, services.GetRequiredService<FolderAddressPort>());
        var reachable = new List<string>();
        var outOfReach = new List<string>();

        foreach (var root in services.GetRequiredService<ICoveLibraryPort>().ReadLibraryRoots())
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

    // Asked before the add: Whisparr checks an add's folder before it refuses a scene it already
    // holds, and that check takes longer the more scenes it holds. A lookup that did not answer is
    // not counted toward the stop, because the add that follows it is.
    //
    // The row answers the scene's id and folder too, so a held scene is read once.
    private async Task<SceneOnInstance?> HeldSceneAsync(
        MonitoringTarget target, string identity, CancellationToken ct)
    {
        try
        {
            return HeldRowIn(
                await target.Instance.ReadHeldSceneCardsAsync([identity], ct).ConfigureAwait(false),
                identity);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.MonitoringRequestContained(
                _log, WhisparrSyncLog.Classify(failure), target.Binding.BaseAddress.Host);
            return null;
        }
    }

    // For a scene no root folder can take. No add follows, so a lookup that did not answer is counted
    // toward the stop here.
    private async Task<SyncRegistration> HeldOrNotAddedAsync(
        MonitoringTarget target, string identity, CancellationToken ct)
    {
        var cards = await ContainedAsync<IReadOnlyDictionary<string, WhisparrHeldCard>?>(
                async () => await target.Instance.ReadHeldSceneCardsAsync([identity], ct)
                    .ConfigureAwait(false),
                target,
                null,
                _log,
                ct)
            .ConfigureAwait(false);
        if (cards is null)
        {
            return SyncRegistration.Offered(null);
        }

        return HeldRowIn(cards, identity) is { } held
            ? SyncRegistration.HeldAs(held)
            : SyncRegistration.NotAdded(MonitorRefusalKind.None);
    }

    private static SceneOnInstance? HeldRowIn(
        IReadOnlyDictionary<string, WhisparrHeldCard> cards, string identity)
        => cards.TryGetValue(identity, out var card)
            ? new SceneOnInstance(
                card.Monitored switch
                {
                    true => MissingSceneState.Monitored,
                    false => MissingSceneState.Unmonitored,
                    null => MissingSceneState.StatusUnknown,
                },
                card.InstanceId,
                card.Path,
                HasFile: card.HasFile)
            : null;

    // Null unless the reader asked, so monitoring costs only where it was asked for. One request at
    // a time: the instance's command queue is the shared resource.
    private Func<string, SyncRegistration, CancellationToken, Task<SceneMonitorTally>>? MonitorFor(
        bool alsoMonitor, MonitoringTarget target)
        => alsoMonitor
            ? (identity, offered, ct) => MonitorOfferedSceneAsync(target, identity, offered, ct)
            : null;

    // The flag is set by the instance's own numeric scene id, which this product does not hold:
    // taken off an accepted add's answer or the lookup's row, or off one read of a scene whose add
    // was refused as already held.
    //
    // Whisparr downloads a monitored scene even while it is on the exclusion list. A held scene is
    // sent no add, so the list is read here for it. A scene that is monitored already gains nothing
    // from the write, so it is not asked about.
    private async Task<SceneMonitorTally> MonitorOfferedSceneAsync(
        MonitoringTarget target,
        string identity,
        SyncRegistration offered,
        CancellationToken ct)
    {
        if (offered.Held is { State: not MissingSceneState.Monitored })
        {
            switch (await ReadExclusionBeforeActingAsync(target, identity, ct).ConfigureAwait(false))
            {
                case { ReadCompleted: false }:
                    return SceneMonitorTally.For(null);
                case { ExclusionId: not null, ByDateGate: false }:
                    return SceneMonitorTally.Excluded;
            }
        }

        var sceneId = offered.InstanceId;

        if (sceneId is null)
        {
            var held = await ContainedAsync(
                () => target.Instance.ReadSceneByRemoteIdAsync(identity, ct),
                target,
                _log,
                ct).ConfigureAwait(false);
            sceneId = held is null ? null : SceneRowProjector.ReadRow(held).InstanceId;
        }

        // No id is no flag to set. Answering nothing counts it as not monitored, which is the
        // reading that claims less rather than more.
        return SceneMonitorTally.For(sceneId is { } named
            ? await ContainedAsync(
                () => target.Instance.SetSceneMonitoredAsync(
                    named,
                    monitored: true,
                    ct),
                target,
                _log,
                ct).ConfigureAwait(false)
            : null);
    }
}
