using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Providers;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;
using IJobUnit = Cove.Core.Interfaces.IJobUnit;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Missing;

// Mark is null where the run cannot start, and Instead is how that run ends. Beside a Mark, Refusal
// says why a scene Whisparr holds no row for cannot be added. Changes is false for a scene that Mark
// would send nothing for.
internal sealed record SceneMarking(
    Func<string, CancellationToken, Task<WrittenScene>>? Mark, Refusal Refusal = default)
{
    internal MissingBulkRun Instead { get; private init; } = MissingBulkRun.NotStarted(Refusal);

    internal Func<string, bool> Changes { get; init; } = _ => true;

    internal static SceneMarking ScenesNotRead { get; } =
        new(Mark: null) { Instead = new MissingBulkRun(MissingBulkRunOutcome.ScenesNotRead) };

    internal static SceneMarking NotStarted(Refusal refusal) => new(null, refusal);
}

internal sealed class SceneMarker(
    WhisparrTargets targets,
    HeldSceneRows rows,
    AddDefaultsResolver adds,
    ProviderEndpointPort endpoints,
    MissingSetReader sets,
    OwnedCopies copies,
    InstanceCatalogueCache cache)
{
    // progress is null where the marking is one step of a run that reports units of its own: Cove
    // takes one declared count, before the first unit.
    //
    // A set that could not be derived whole marks nothing. Marking part of it would report a
    // completed run, and under an unread exclusion list it can hold scenes the user excluded.
    internal async Task<MissingBulkRun> RunAsync(
        MissingBulkBatch batch, string? checkedAddress, IJobProgress? progress, CancellationToken ct)
    {
        try
        {
            if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target)
            {
                return MissingBulkRun.NotStarted(RefusalKind.NotConfigured);
            }

            var marking = await (batch.Verb is MissingBulkVerb.Exclude or MissingBulkVerb.RemoveExclusion
                ? AimAtExclusionsAsync(batch, target, ct)
                : AimAsync(batch, target, ct)).ConfigureAwait(false);
            if (marking.Mark is null)
            {
                return marking.Instead;
            }

            return (batch.Selected ?? await ReadListedAsync(batch, target, ct).ConfigureAwait(false))
                is { } scenes
                    ? await MarkAsync(scenes, marking, target, batch.LeavesOutCopies, progress, ct)
                        .ConfigureAwait(false)
                    : new MissingBulkRun(MissingBulkRunOutcome.ScenesNotRead);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new MissingBulkRun(MissingBulkRunOutcome.ScenesOffered) { Ending = RunEnding.Cancelled };
        }
        finally
        {
            // Left held, the next page would show the flags from before this run. A run that threw
            // may have written first.
            cache.Forget();
        }
    }

    // Repeats are dropped first: a selection can carry one identifier twice, which would issue two
    // adds. The source is asked about a batch just before its scenes are marked, so a long run starts
    // at once and one that is stopped has asked for nothing it did not use.
    private async Task<MissingBulkRun> MarkAsync(
        IReadOnlyList<string> providerSceneIds,
        SceneMarking marking,
        WhisparrTarget target,
        bool leavesOutCopies,
        IJobProgress? progress,
        CancellationToken ct)
    {
        List<string> scenes = [.. providerSceneIds.Distinct(StringComparer.Ordinal)];
        if (scenes.Count == 0)
        {
            return new MissingBulkRun(MissingBulkRunOutcome.NothingToMark);
        }

        var run = new Marked(marking, new SceneWrites(target), progress);
        var ending = await RunReport.EndingOfAsync(MarkEachAsync, ct).ConfigureAwait(false);
        var outcome = ending is RunEnding.Reached && run.Tally.EveryOneFailed
            ? MissingBulkRunOutcome.EverySceneFailed
            : MissingBulkRunOutcome.ScenesOffered;
        return new MissingBulkRun(outcome, marking.Refusal)
        {
            Ending = ending,
            Scenes = run.Tally,
            Unchecked = run.Unchecked,
        };

        async Task MarkEachAsync()
        {
            progress?.DeclareUnitCount(leavesOutCopies ? scenes.Count + 1 : scenes.Count);
            var batches = copies.InBatchesAsync(
                target.Source!.Value, scenes, scene => leavesOutCopies && marking.Changes(scene), ct);
            try
            {
                await foreach (var batch in batches.ConfigureAwait(false))
                {
                    await run.MarkAsync(batch, ct).ConfigureAwait(false);
                }
            }
            finally
            {
                await run.Writes.SettleAsync(ct).ConfigureAwait(false);
            }

            ReportLibraryCheck(leavesOutCopies, progress, run.Unchecked.Count);
        }
    }

    private sealed class Marked(SceneMarking marking, SceneWrites writes, IJobProgress? progress)
    {
        internal RegistrationTally Tally { get; } = new();

        internal (int Count, string? NotAnsweredBy) Unchecked { get; private set; }

        internal SceneWrites Writes => writes;

        internal async Task MarkAsync(CheckedBatch batch, CancellationToken ct)
        {
            foreach (var providerSceneId in batch.Scenes)
            {
                ct.ThrowIfCancellationRequested();
                using var unit = progress?.StartUnit(providerSceneId);
                var marked = batch.Copies.Contains(providerSceneId)
                    ? SceneRegistration.MayBeOwned
                    : await marking.Mark!(providerSceneId, ct).ConfigureAwait(false);
                if (marked.Unsettled is not { } unsettled)
                {
                    Record(marked.Registration, batch.NotAnsweredBy, unit);
                    continue;
                }

                writes.Hold(unsettled, ended =>
                {
                    // Cove keeps a unit that was not completed, so this goes on with the same one.
                    using var sameUnit = progress?.StartUnit(providerSceneId);
                    Record(ended, batch.NotAnsweredBy, sameUnit);
                });
                if (writes.IsFull)
                {
                    await writes.SettleAsync(ct).ConfigureAwait(false);
                }
            }
        }

        private void Record(SceneRegistration registration, string? notAnsweredBy, IJobUnit? unit)
        {
            Tally.Record(registration);
            if (notAnsweredBy is not null && registration is SceneRegistration.Registered)
            {
                Unchecked = (Unchecked.Count + 1, notAnsweredBy);
            }

            unit?.Complete(RegistrationTally.UnitOutcomeOf(registration));
        }
    }

    // The tab shows no result of a run whose every unit succeeded, so the check is a unit too.
    private static void ReportLibraryCheck(bool wasAskedFor, IJobProgress? progress, int leftUnchecked)
    {
        if (!wasAskedFor)
        {
            return;
        }

        using var unit = progress?.StartUnit("library-check");
        unit?.Complete(leftUnchecked == 0 ? JobUnitOutcome.Succeeded : JobUnitOutcome.Skipped);
    }

    // Whisparr would monitor a scene on its exclusion list and download it, so a monitoring run
    // leaves out the selected scenes the list names. A list not read whole cannot say a scene is
    // not on it, so the run marks none. The scenes the tab lists have the excluded ones taken out
    // already.
    private async Task<SceneMarking> AimAsync(
        MissingBulkBatch batch, WhisparrTarget target, CancellationToken runCt)
    {
        var marking = await ComposeAsync(batch, target, runCt).ConfigureAwait(false);
        if (marking.Mark is null || batch.Verb != MissingBulkVerb.Monitor)
        {
            return marking;
        }

        var mark = UnlessExcludedSince(marking.Mark, marking.Changes, target);
        if (batch.Selected is not { } selected)
        {
            return marking with { Mark = mark };
        }

        var exclusions = await target.Instance.ReduceExclusionsAsync(selected, runCt).ConfigureAwait(false);
        if (exclusions.Value is not { } excluded)
        {
            return SceneMarking.ScenesNotRead;
        }

        return marking with
        {
            Mark = (providerSceneId, markCt) => excluded.Contains(providerSceneId)
                ? Task.FromResult<WrittenScene>(SceneRegistration.Excluded)
                : mark(providerSceneId, markCt),
            Changes = scene => !excluded.Contains(scene) && marking.Changes(scene),
        };
    }

    // The user can exclude a scene while the run waits for the fingerprints.
    private static Func<string, CancellationToken, Task<WrittenScene>> UnlessExcludedSince(
        Func<string, CancellationToken, Task<WrittenScene>> mark,
        Func<string, bool> changes,
        WhisparrTarget target)
        => async (providerSceneId, markCt) =>
        {
            target.Unanswered.ThrowIfStopped();

            if (!changes(providerSceneId))
            {
                return await mark(providerSceneId, markCt).ConfigureAwait(false);
            }

            // An answer here does not start the count of lost requests again: the writes between
            // these reads can be the ones that are lost.
            var exclusion = await target.Instance.FindSceneExclusionAsync(providerSceneId, markCt)
                .ConfigureAwait(false);
            if (exclusion.Value is not { } listed)
            {
                target.Unanswered.NotAnswered();
                return SceneRegistration.Unanswered;
            }

            return listed.ExclusionId is null
                ? await mark(providerSceneId, markCt).ConfigureAwait(false)
                : SceneRegistration.Excluded;
        };

    // A scene that is no longer excluded and still monitored can be downloaded, so a run that removes
    // exclusions first reads which ones are. An exclude reads each scene as it comes to it.
    private static async Task<SceneMarking> AimAtExclusionsAsync(
        MissingBulkBatch batch, WhisparrTarget target, CancellationToken runCt)
    {
        if (target.Source is null)
        {
            return SceneMarking.NotStarted(target.SourceRefusal);
        }

        var removes = batch.Verb == MissingBulkVerb.RemoveExclusion;
        IReadOnlyDictionary<string, WhisparrHeldCard>? held = null;
        if (removes)
        {
            List<string> selected = [.. batch.Selected!.Distinct(StringComparer.Ordinal)];
            held = await SceneReader.ReadHeldAsync(selected, target, runCt).ConfigureAwait(false);
            if (held is null)
            {
                return SceneMarking.ScenesNotRead;
            }
        }

        return new SceneMarking(MarkAsync);

        async Task<WrittenScene> MarkAsync(string providerSceneId, CancellationToken markCt)
        {
            target.Unanswered.ThrowIfStopped();

            var scene = new SceneVerbTarget(target, providerSceneId);
            return await (removes
                ? scene.RemoveExclusionAsync(markCt)
                : scene.ExcludeAsync(title: null, markCt)).ConfigureAwait(false) switch
            {
                { Kind: RefusalKind.None } when held?.GetValueOrDefault(providerSceneId) is { Monitored: true }
                    => SceneRegistration.StillMonitored,
                { Kind: RefusalKind.None } => SceneRegistration.Registered,
                { Kind: RefusalKind.SceneIsAlreadyExcluded or RefusalKind.SceneIsNotExcluded }
                    => SceneRegistration.AlreadyHeld,
                { Kind: RefusalKind.InstanceRefused } => SceneRegistration.Refused,
                _ => SceneRegistration.Unanswered,
            };
        }
    }

    // Marking changes the flag of the row Whisparr already holds. The catalogue is read once for
    // the run, so the run costs one read and one write per scene whose flag differs.
    //
    // Only a monitoring run adds the scenes with no row. An add that could not be composed stops
    // none of the flag changes.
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

        var begunBefore = target.Unsettled.Begun;
        var held = await rows.ReadAsync(batch.Kind, batch.CoveId, source, target, runCt)
            .ConfigureAwait(false);

        if (held.Refusal.Kind is RefusalKind.AnswerTooLargeToRead)
        {
            return SceneMarking.NotStarted(held.Refusal);
        }

        // A catalogue that was not read says nothing about which scenes Whisparr holds, so the run
        // marks none. An entity Whisparr does not hold has no rows, and every scene is an add.
        if (held.Refusal.Kind is RefusalKind.DidNotReachWhisparr)
        {
            return SceneMarking.ScenesNotRead;
        }

        return new SceneMarking(MarkAsync, adding.Refusal)
        {
            Changes = scene => IsToChange(held.Value?.GetValueOrDefault(scene), monitored, adding.Value is not null),
        };

        async Task<WrittenScene> MarkAsync(string providerSceneId, CancellationToken markCt)
        {
            target.Unanswered.ThrowIfStopped();

            if (held.Value?.GetValueOrDefault(providerSceneId) is not { InstanceSceneId: { } sceneId } row)
            {
                if (!monitored)
                {
                    return SceneRegistration.NotHeld;
                }

                return adding.Value is { } add
                    ? Offered(providerSceneId, await add(providerSceneId, markCt).ConfigureAwait(false))
                    : SceneRegistration.NotAdded;
            }

            // Whisparr answers a write that changes nothing with success, so the write would count
            // the scene as newly marked.
            if (row.Monitored == monitored)
            {
                target.Unsettled.Withdraw(
                    target.Binding.Instance, sceneId, SceneSetting.Monitored(monitored), begunBefore);
                return SceneRegistration.AlreadyHeld;
            }

            return await SceneWrites.SendAsync(
                    target,
                    new SceneWrite(sceneId, providerSceneId, SceneSetting.Monitored(monitored)),
                    markCt)
                .ConfigureAwait(false);
        }

        // An add Whisparr turns down because it already holds the scene neither reads nor sets that
        // scene's monitored flag, so the run counts it as refused.
        static WrittenScene Offered(string providerSceneId, AddedScene added)
        {
            if (added is { Taken: true, Entry: { Monitored: false, EntityId: var sceneId } })
            {
                return new WrittenScene(
                    SceneRegistration.Registered,
                    new SceneWrite(sceneId, providerSceneId, SceneSetting.Monitored(true)));
            }

            var registration = SceneRegistrar.Classify(added);
            return registration is SceneRegistration.AlreadyHeld ? SceneRegistration.Refused : registration;
        }
    }

    private static bool IsToChange(WhisparrCatalogueScene? row, bool monitored, bool canAdd)
        => row is { InstanceSceneId: not null } ? row.Monitored != monitored : canAdd;

    // The caller answers for the exclusion list. Composed once for the run, because composing
    // counts files in the library.
    private async Task<Resolved<Func<string, CancellationToken, Task<AddedScene>>>> ComposeAddAsync(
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
        return new Func<string, CancellationToken, Task<AddedScene>>((providerSceneId, markCt)
            => registrar.AddAsync(providerSceneId, monitored: true, composeWith, folder: null, markCt));
    }

    // The same request as the grid's read, so the run marks what the user was looking at. No order
    // is asked for, because an order does not change the set.
    private async Task<IReadOnlyList<string>?> ReadListedAsync(
        MissingBulkBatch batch, WhisparrTarget target, CancellationToken ct)
    {
        var (context, _) = MissingPageContext.Of(target, endpoints);
        if (context is null)
        {
            return null;
        }

        // The set reader takes only the endpoint of the owned scenes from the provider, for an
        // entity that has its own identifier. So a library with no metadata server set up marks the
        // same scenes.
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
            MissingFilterForm.Read(batch.Filters));

        return await sets.NarrowedSceneIdsAsync(request, context, ct).ConfigureAwait(false);
    }
}
