using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using WhisparrSync.Providers;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Missing;

// How one run marks its scenes. Mark is null where the run cannot start, and Instead is how that run
// ends. Beside a Mark, Refusal says why a scene the instance holds no row for cannot be added.
internal sealed record SceneMarking(
    Func<string, CancellationToken, Task<SceneRegistration>>? Mark, Refusal Refusal = default)
{
    internal MissingBulkRun Instead { get; private init; } = MissingBulkRun.NotStarted(Refusal);

    internal static SceneMarking ScenesNotRead { get; } =
        new(Mark: null) { Instead = new MissingBulkRun(MissingBulkRunOutcome.ScenesNotRead) };

    internal static SceneMarking NotStarted(Refusal refusal) => new(null, refusal);
}

/// <summary>Marks the scenes of one studio or performer as monitored or not, or adds them.</summary>
internal sealed class SceneMarker(
    WhisparrTargets targets,
    HeldSceneRows rows,
    AddDefaultsResolver adds,
    ProviderEndpointPort endpoints,
    MissingPagePlanner planner,
    InstanceCatalogueCache cache,
    ILogger<SceneMarker> log)
{
    // Reached by the jobs of the Missing tab, and by monitoring an entity the instance already held,
    // whose listed scenes the entity's own flag does not reach.
    //
    // progress is null where the marking is one step of a run that reports units of its own. The host
    // takes one declared count, before the first unit.
    //
    // A set that could not be derived whole marks nothing, and the run reports why. Marking part of
    // it would report a completed run over a set that was never whole, and under an unread
    // exclusion list the set carries the scenes the reader excluded.
    internal async Task<MissingBulkRun> RunAsync(
        MissingBulkBatch batch, string? checkedAddress, IJobProgress? progress, CancellationToken ct)
    {
        try
        {
            var marking = await AimAsync(batch, checkedAddress, ct).ConfigureAwait(false);
            if (marking.Mark is not { } mark)
            {
                return marking.Instead;
            }

            return (batch.Selected ?? await ReadListedAsync(batch, checkedAddress, ct).ConfigureAwait(false))
                is { } scenes
                    ? await MarkAsync(scenes, mark, marking.Refusal, progress, ct).ConfigureAwait(false)
                    : new MissingBulkRun(MissingBulkRunOutcome.ScenesNotRead);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new MissingBulkRun(MissingBulkRunOutcome.Cancelled);
        }
        finally
        {
            // The run wrote to the instance, so what the catalogue held describes a state that has
            // moved. Left held, the page read after this run draws the flags from before it and the
            // reader sees their own gesture do nothing. A run that threw may have written first.
            cache.Forget();
        }
    }

    // Repeats are dropped before any request: a page's selection can carry one identifier twice,
    // and offering it twice issues two adds.
    //
    // A stop classifies as cancelled, not failed: what was already marked is in the instance's
    // catalogue and there is nothing to undo.
    private static async Task<MissingBulkRun> MarkAsync(
        IReadOnlyList<string> providerSceneIds,
        Func<string, CancellationToken, Task<SceneRegistration>> mark,
        Refusal addRefusal,
        IJobProgress? progress,
        CancellationToken ct)
    {
        List<string> scenes = [.. providerSceneIds.Distinct(StringComparer.Ordinal)];
        if (scenes.Count == 0)
        {
            return new MissingBulkRun(MissingBulkRunOutcome.NothingToMark);
        }

        var tally = new RegistrationTally();

        try
        {
            progress?.DeclareUnitCount(scenes.Count);
            foreach (var providerSceneId in scenes)
            {
                ct.ThrowIfCancellationRequested();
                using var unit = progress?.StartUnit(providerSceneId);
                var registration = await mark(providerSceneId, ct).ConfigureAwait(false);
                tally.Record(registration);
                unit?.Complete(SyncLibraryPlanner.OutcomeFor(registration));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Ended(MissingBulkRunOutcome.Cancelled);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return Ended(MissingBulkRunOutcome.StoppedAnswering);
        }

        var run = Ended(MissingBulkRunOutcome.Completed);
        return run.Failed == scenes.Count
            ? run with { Outcome = MissingBulkRunOutcome.EverySceneFailed }
            : run;

        MissingBulkRun Ended(MissingBulkRunOutcome outcome)
            => new(
                outcome,
                tally.Registered,
                tally.AlreadyHeld,
                tally.Refused,
                tally.Excluded,
                tally.Unanswered,
                tally.NotHeld,
                tally.NotAdded,
                addRefusal);
    }

    // Whisparr would monitor a scene on its exclusion list and download it, so a monitoring run
    // leaves out the selected scenes the list names. A list not read whole cannot say a scene is not
    // on it, so the run marks none. The scenes the tab lists have the excluded ones taken out already.
    private async Task<SceneMarking> AimAsync(
        MissingBulkBatch batch, string? checkedAddress, CancellationToken runCt)
    {
        if (await targets.ResolveForRunAsync(checkedAddress, runCt).ConfigureAwait(false) is not { } target)
        {
            return SceneMarking.NotStarted(MonitorRefusalKind.NotConfigured);
        }

        var marking = await ComposeAsync(batch, target, runCt).ConfigureAwait(false);
        if (marking.Mark is not { } mark
            || batch is not { Verb: MissingBulkVerb.Monitor, Selected: { } selected })
        {
            return marking;
        }

        var exclusions = await target.Instance.ReduceExclusionsAsync(selected, runCt).ConfigureAwait(false);
        if (exclusions.Value is not { } excluded)
        {
            return SceneMarking.ScenesNotRead;
        }

        return marking with
        {
            Mark = (providerSceneId, markCt) => excluded.Contains(providerSceneId)
                ? Task.FromResult(SceneRegistration.Excluded)
                : mark(providerSceneId, markCt),
        };
    }

    // How one marking run marks, whether its scenes came from a selection or from a whole catalogue.
    // Marking is a flip of the row the instance already holds wherever its catalogue names one. The
    // rows come from the entity's own catalogue as the instance holds it when the run starts, not
    // from the copy the page was drawn from. It is read once for the whole run and kept by provider
    // id, so the run costs one catalogue read plus one write per scene whose flag differs rather
    // than a read per scene.
    //
    // The add carries the scenes the catalogue names no row for, and only a monitoring run carries
    // it: such a scene was never asked for, so an unmonitoring run sends nothing for it. An add that
    // could not be composed stops none of the flips.
    private async Task<SceneMarking> ComposeAsync(
        MissingBulkBatch batch, WhisparrTarget target, CancellationToken runCt)
    {
        if (target.Source is not { } source)
        {
            return SceneMarking.NotStarted(target.SourceRefusal);
        }

        var monitored = batch.Verb == MissingBulkVerb.Monitor;
        var adding = monitored
            ? await ComposeAddAsync(new MonitoredEntity(batch.Kind, batch.CoveId), target, runCt)
                .ConfigureAwait(false)
            : default;

        var held = await rows.ReadAsync(batch.Kind, batch.CoveId, source, target, runCt)
            .ConfigureAwait(false);

        if (held.Refusal.Kind is MonitorRefusalKind.AnswerTooLargeToRead)
        {
            return SceneMarking.NotStarted(held.Refusal);
        }

        // A catalogue that was not read says nothing about which scenes the instance holds, so the run
        // marks none. An entity the instance does not hold has no rows, and every scene is an add.
        if (held.Refusal.Kind is MonitorRefusalKind.DidNotReachWhisparr)
        {
            return SceneMarking.ScenesNotRead;
        }

        return new SceneMarking(MarkAsync, adding.Refusal);

        async Task<SceneRegistration> MarkAsync(string providerSceneId, CancellationToken markCt)
        {
            target.Unanswered.ThrowIfStopped();

            if (held.Value?.GetValueOrDefault(providerSceneId) is not { InstanceSceneId: { } sceneId } row)
            {
                if (!monitored)
                {
                    return SceneRegistration.NotHeld;
                }

                return adding.Value is { } add
                    ? Offered(await add(providerSceneId, markCt).ConfigureAwait(false))
                    : SceneRegistration.NotAdded;
            }

            // Whisparr answers a write that changes nothing with success, so the write would count
            // the scene as newly marked.
            if (row.Monitored == monitored)
            {
                return SceneRegistration.AlreadyHeld;
            }

            return SceneRegistrar.Classify(
                target.Counted(
                    await target.Instance.SetSceneMonitoredAsync(sceneId, monitored, markCt)
                        .ConfigureAwait(false)));
        }

        // An add Whisparr turns down because it already holds the scene neither reads nor sets that
        // scene's monitored flag, so the run counts it as refused rather than as already monitored.
        static SceneRegistration Offered(SceneRegistration added)
            => added is SceneRegistration.AlreadyHeld ? SceneRegistration.Refused : added;
    }

    // For a scene a reader asked for by name, whose caller answers for the exclusion list.
    //
    // Composed once for the run rather than once per scene. The agreement is cached per library root,
    // but a per-scene composition would still repeat the counts for every scene in a page.
    private async Task<Resolved<Func<string, CancellationToken, Task<SceneRegistration>>>> ComposeAddAsync(
        MonitoredEntity owner, WhisparrTarget target, CancellationToken runCt)
    {
        var defaults = await adds
            .ForEntityInRunAsync(target, owner, runCt)
            .ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return defaults.Refusal;
        }

        var registrar = new SceneRegistrar(target);
        return new Func<string, CancellationToken, Task<SceneRegistration>>(async (providerSceneId, markCt)
            => SceneRegistrar.Classify(
                await registrar.AddAsync(providerSceneId, monitored: true, composeWith, folder: null, markCt)
                    .ConfigureAwait(false)));
    }

    // Null where the set could not be derived. It uses the same request shape as the grid's read,
    // so the run marks what the reader was looking at. No ordering is asked for: an ordering decides
    // which page a scene lands on and not whether it is in the set.
    private async Task<IReadOnlyList<string>?> ReadListedAsync(
        MissingBulkBatch batch, string? checkedAddress, CancellationToken ct)
    {
        var (context, _) = MissingPageContext.Of(
            await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false), endpoints);
        if (context is null)
        {
            return null;
        }

        // The planner takes the endpoint owned scenes are matched under from the provider, and reads
        // nothing from the provider itself for an entity carrying its own identifier. A library with
        // no metadata server set up therefore marks the same scenes as one with it.
        if (context.Provider is null)
        {
            context = context with
            {
                Provider = new ResolvedProvider(
                    IdentityEndpoint.StandardFor(context.Source),
                    ApiKey: string.Empty,
                    MaxRequestsPerMinute: 0),
            };
        }

        var request = new MissingPageRequest(
            batch.Kind,
            batch.CoveId,
            Page: 1,
            RouteInput.MissingPerPage,
            Sort: null,
            batch.TitleSearch,
            MissingFilterForm.Read(batch.Filters),
            MenusAlreadyHeld: true);

        try
        {
            return await planner.NarrowedSceneIdsAsync(request, context, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return null;
        }
    }
}
