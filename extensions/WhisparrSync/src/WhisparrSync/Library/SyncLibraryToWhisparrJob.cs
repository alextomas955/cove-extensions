using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Library;

// Everything the run acts through is resolved at start: the profile, the root and the connected
// instance are each the reader's to change while a run is queued.
internal sealed class SyncLibraryToWhisparrJob(
    SetupRecheck setup,
    WhisparrTargets targets,
    LinkAiming aiming,
    SyncCount count,
    IServiceProvider services,
    ILogger<SyncLibraryToWhisparrJob> log)
{
    internal async Task RunAsync(bool alsoMonitor, CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        var linked = new LinkTally();
        var (reached, aimed) = await AimAsync(alsoMonitor, checkedAddress, linked, progress, ct)
            .ConfigureAwait(false);
        var run = await SyncLibraryJob.RunAsync(services, aimed, progress, ct).ConfigureAwait(false);

        try
        {
            await EndAsync(reached.Binding, run, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (
            ct.IsCancellationRequested && run.Ending is RunEnding.Reached && !run.NothingToRegister)
        {
            // Every scene was offered before the stop, so the summary does not say yet that the job
            // stopped.
            progress.SetSummary(SyncLibraryJob.SummaryOf(
                run with { Ending = RunEnding.Cancelled }, alsoMonitor, linked));
            throw;
        }

        if (run.EverySceneFailed)
        {
            // The linking half of the summary holds the reason a scene was not added.
            throw new InvalidOperationException(run.NotAdded > 0
                ? SyncLibraryJob.SummaryOf(run, alsoMonitor, linked)
                : SyncLibraryPlanner.SummaryOf(run, alsoMonitor));
        }
    }

    // Scenes only: the instance creates a scene's studio and performers itself, so there is no
    // studio or performer pass, and no catalogue refresh, which is a per-entity act with no
    // single entity here.
    //
    // A run that cannot be aimed offers no scene, so it fails with the reason and records no sync.
    private async Task<(WhisparrTarget Reached, SyncLibraryAiming Aimed)> AimAsync(
        bool alsoMonitor,
        string? checkedAddress,
        LinkTally linked,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } reached)
        {
            throw RunReport.NothingAdded(MonitorRefusalKind.NotConfigured, progress);
        }

        if (reached.Source is not { } source)
        {
            throw RunReport.NothingAdded(reached.SourceRefusal, progress);
        }

        // Which library roots this instance can reach, worked out once per run. Asked through
        // the root overload: a root is not a folder beneath itself, so the folder overload puts
        // every root under none and the ranking collapses.
        var ranked = await RankedRootsAsync(reached, services, ct).ConfigureAwait(false);

        // Added unmonitored: these are scenes the library already holds. The reader's monitor
        // choice is applied afterwards, to added and already-held scenes alike.
        var (adding, _) = await AddDefaultsResolver.ReadRunWideAsync(reached, ct).ConfigureAwait(false);
        if (adding.Value is not { } runWide)
        {
            throw RunReport.NothingAdded(adding.Refusal, progress);
        }

        return (reached, new SyncLibraryAiming(
            source,
            (identity, placement, sceneCt)
                => OwnedSceneOffer.OfferAsync(reached, runWide, identity, placement, sceneCt),
            OwnedSceneOffer.MonitorFor(alsoMonitor, reached),
            Link: aiming.AimedAt(reached),
            RootOrder: ranked.Order,
            OutOfReach: ranked.OutOfReach,
            Tree: aiming.TreeFor(source),
            Sweep: new TreeSweepStep(services.GetRequiredService<TimeProvider>()),
            Tally: linked,
            Relocate: RelocatingScenesThrough(reached),
            IdentifyFiles: IdentifyingFilesIn(services, source),
            ReadFile: LinkAiming.ReadingFilesThrough(reached)));
    }

    // What follows the last offer: the sync is recorded, and the counts are taken again.
    private async Task EndAsync(WhisparrBinding aimedAt, SyncLibraryRun run, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // Failed rather than completed, so the run does not read as a sync that reached every scene.
        if (run.Ending is RunEnding.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (!run.EverySceneFailed)
        {
            await RecordLibrarySyncedAsync(
                    services.GetRequiredService<IExtensionServiceScopeFactory>(),
                    aimedAt.BaseAddress.ToString(),
                    ct)
                .ConfigureAwait(false);
        }

        await CountAgainAsync(aimedAt.Instance, ct).ConfigureAwait(false);
    }

    // The counts were forgotten when the run was enqueued, so they are taken again here, for a reader
    // who comes back after it ended. A count that fails leaves the run's own result standing. A
    // count that fails or is cancelled is held as a failure for the page to state.
    private async Task CountAgainAsync(string instance, CancellationToken ct)
    {
        try
        {
            await count.CountAsync(ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException failure) when (!ct.IsCancellationRequested)
        {
            WhisparrSyncLog.CountAfterSyncDidNotFinish(log, WhisparrSyncLog.Classify(failure));
            HoldFailure();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            HoldFailure();
            throw;
        }

        void HoldFailure()
            => services.GetRequiredService<SyncPreviewCache>().HoldRecountFailure(instance);
    }

    // Withheld where a save moved the address while the run was going: the instant describes an
    // instance the stored connection no longer names.
    private static async Task RecordLibrarySyncedAsync(
        IExtensionServiceScopeFactory scopes, string aimedAt, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();

        await services.GetRequiredService<OptionsWriter>().MutateCheckingAddressAsync(
            aimedAt,
            (stored, stillThere) => stillThere
                ? stored with
                {
                    Connection = stored.ConnectionOrNew(now) with { LastLibrarySyncAtUtc = now },
                }
                : stored,
            ct).ConfigureAwait(false);
    }

    // The row the lookup answered, or one read of the scene where the add's refusal said it is held,
    // then the move. The row carries the folder the instance records the scene at, which no add
    // answers: an add for a scene already held is refused and says nothing about where it sits.
    private static Func<string, SyncRegistration, EntityPlacement, CancellationToken, Task<TreeRelocation>>
        RelocatingScenesThrough(WhisparrTarget target)
    {
        var read = LinkAiming.ReadingHeldScenesThrough(target);
        var move = LinkAiming.MovingHeldScenesThrough(target);

        return async (remoteId, answered, intended, ct)
            => (answered.Held ?? await read(remoteId, ct).ConfigureAwait(false)) is { } held
                ? await move(held, intended, ct).ConfigureAwait(false)
                : TreeRelocation.NothingToCompare;
    }

    // Reachable roots first, then the rest, one probe each: a root it cannot reach refuses every
    // folder under it, so asking per folder costs a request apiece to learn what the root already
    // said.
    private static async Task<(IReadOnlyList<string> Order, IReadOnlyList<string> OutOfReach)>
        RankedRootsAsync(WhisparrTarget target, IServiceProvider services, CancellationToken ct)
    {
        var addressing = services.GetRequiredService<FolderAddressPort>();
        var reachable = new List<string>();
        var outOfReach = new List<string>();

        foreach (var root in services.GetRequiredService<LibraryRoots>().Read())
        {
            var addressed = await addressing.AgreedRootAsync(target.Instance, root, ct).ConfigureAwait(false);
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
        var identities = services.GetRequiredService<LibrarySceneIdentityPort>();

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
}
