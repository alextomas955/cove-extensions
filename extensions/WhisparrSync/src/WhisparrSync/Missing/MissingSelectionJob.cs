using System.Diagnostics;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Missing;

/// <summary>Marks a selection of missing scenes, or searches for them.</summary>
internal sealed class MissingSelectionJob(
    SetupRecheck setup, WhisparrTargets targets, SceneMarker marker, InstanceCatalogueCache cache)
{
    internal async Task RunAsync(MissingBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        await (batch.Verb == MissingBulkVerb.Search
                ? SearchAsync(batch, progress, ct)
                : MarkAsync(batch, progress, ct))
            .ConfigureAwait(false);
    }

    private async Task<string?> CheckedAddressAsync(CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        return refused is null
            ? checkedAddress
            : throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
    }

    private async Task MarkAsync(
        MissingBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await CheckedAddressAsync(progress, ct).ConfigureAwait(false);
        MissingBulkRun run;
        try
        {
            run = await MissingBulkJob
                .RunAsync(
                    runCt => ComposeSelectionMarkAsync(batch, checkedAddress, runCt),
                    _ => Task.FromResult<IReadOnlyList<string>?>(batch.ProviderSceneIds),
                    progress,
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            // The run wrote to the instance, so what the catalogue held describes a state that has
            // moved. Left held, the page read after this run draws the flags from before it and the
            // reader sees their own gesture do nothing. A run that threw may have written first.
            cache.Forget();
        }

        new RunReport(MissingBulkJob.SummaryOf(run, batch.Verb), run.Ending)
        {
            NothingWorked = run.NothingWorked,
        }.End(progress, ct);
    }

    // A run that sent nothing because Whisparr did not answer or declined is a failed one, and the
    // reader is told why. A stop propagates as a cancellation.
    //
    // A search Whisparr took and did not confirm is a failed unit for each scene: a scene reported as
    // done is one Cove knows is being searched for.
    private async Task SearchAsync(
        MissingBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
    {
        MissingBulkSearchRun run;
        try
        {
            var checkedAddress = await CheckedAddressAsync(progress, ct).ConfigureAwait(false);
            run = await SearchSelectionAsync(batch, checkedAddress, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException stopped) when (ct.IsCancellationRequested)
        {
            progress.SetSummary(stopped is SearchCancelledException
                ? SummaryCounts.CancelledBehindASearch
                : SummaryCounts.Outcome("searched", CountedNoun.Scene, 0, RunEnding.Cancelled));
            throw;
        }

        ReportUnits(batch, run, progress);

        new RunReport(MissingBulkSearch.SummaryOf(run))
        {
            NothingWorked = run.Outcome is MissingBulkSearchOutcome.NotStarted
                or MissingBulkSearchOutcome.ScenesNotRead
                or MissingBulkSearchOutcome.NotReached
                or MissingBulkSearchOutcome.Declined,
        }.End(progress, ct);
    }

    // One command carried every scene, so the units are reported from its one answer.
    private static void ReportUnits(MissingBulkBatch batch, MissingBulkSearchRun run, CoreJobProgress progress)
    {
        if (run.Outcome is MissingBulkSearchOutcome.NotStarted or MissingBulkSearchOutcome.ScenesNotRead)
        {
            return;
        }

        var named = run.Outcome is MissingBulkSearchOutcome.Unconfirmed
            ? JobUnitOutcome.Failed
            : JobUnitOutcome.Succeeded;
        var rest = run.Outcome is MissingBulkSearchOutcome.NotReached or MissingBulkSearchOutcome.Declined
            ? JobUnitOutcome.Failed
            : JobUnitOutcome.Skipped;
        List<string> selected = [.. batch.ProviderSceneIds.Distinct(StringComparer.Ordinal)];
        progress.DeclareUnitCount(selected.Count);
        foreach (var scene in selected)
        {
            using var unit = progress.StartUnit(scene);
            unit.Complete(run.Searched.Contains(scene) ? named : rest);
        }
    }

    // Whisparr would monitor a scene on its exclusion list and download it, so a monitoring run
    // leaves out the selected scenes the list names. A list not read whole cannot say a scene is not
    // on it, so the run marks none.
    private async Task<SceneMarking> ComposeSelectionMarkAsync(
        MissingBulkBatch batch, string? checkedAddress, CancellationToken runCt)
    {
        if (await targets.ResolveForRunAsync(checkedAddress, runCt).ConfigureAwait(false) is not { } target)
        {
            return SceneMarking.NotStarted(MonitorRefusalKind.NotConfigured);
        }

        var marking = await marker.ComposeAsync(batch.Kind, batch.CoveId, batch.Verb, target, runCt)
            .ConfigureAwait(false);
        if (marking.Mark is not { } mark || batch.Verb != MissingBulkVerb.Monitor)
        {
            return marking;
        }

        var exclusions = await target.Instance.ReduceExclusionsAsync(batch.ProviderSceneIds, runCt)
            .ConfigureAwait(false);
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

    // The command names the instance's own scene ids, and the selection carries the provider's, so
    // the entity's catalogue is read once to translate them. One command carries every scene, so each
    // is searched once. A scene the instance holds no row for has no id to name and is counted apart.
    // So is a scene on the exclusion list, which Whisparr would search for and download.
    private async Task<MissingBulkSearchRun> SearchSelectionAsync(
        MissingBulkBatch batch, string? checkedAddress, CancellationToken ct)
    {
        List<string> selected = [.. batch.ProviderSceneIds.Distinct(StringComparer.Ordinal)];

        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target)
        {
            return MissingBulkSearchRun.NotStarted(MonitorRefusalKind.NotConfigured);
        }

        if (target.Source is not { } source)
        {
            return MissingBulkSearchRun.NotStarted(target.SourceRefusal);
        }

        var held = await marker.ReadHeldRowsAsync(batch.Kind, batch.CoveId, source, target, ct)
            .ConfigureAwait(false);
        if (held.Value is not { } rows)
        {
            if (held.Refusal.Kind is MonitorRefusalKind.InstanceHoldsNoSuchEntity)
            {
                return new MissingBulkSearchRun(MissingBulkSearchOutcome.NothingToSearch, [], selected.Count);
            }

            return held.Refusal.Kind is MonitorRefusalKind.AnswerTooLargeToRead
                ? MissingBulkSearchRun.NotStarted(MonitorRefusalKind.AnswerTooLargeToRead)
                : new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []);
        }

        var exclusions = await target.Instance.ReduceExclusionsAsync(selected, ct).ConfigureAwait(false);
        if (exclusions.Value is not { } listed)
        {
            return new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []);
        }

        List<string> known = [.. selected.Where(rows.ContainsKey)];
        List<string> searched = [.. known.Where(providerSceneId => !listed.Contains(providerSceneId))];
        var withoutAnEntry = selected.Count - known.Count;
        var excluded = known.Count - searched.Count;
        if (searched.Count == 0)
        {
            return new MissingBulkSearchRun(
                MissingBulkSearchOutcome.NothingToSearch, [], withoutAnEntry, excluded);
        }

        List<int> named =
            [.. searched.Select(providerSceneId => rows[providerSceneId].InstanceSceneId).OfType<int>()];
        return await SceneSearch.SearchConfirmedAsync(target, named, ct).ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed => new MissingBulkSearchRun(
                MissingBulkSearchOutcome.Searching, searched, withoutAnEntry, excluded),
            SceneSearchOutcome.Unconfirmed => new MissingBulkSearchRun(
                MissingBulkSearchOutcome.Unconfirmed, searched, withoutAnEntry, excluded),
            SceneSearchOutcome.DidNotReach
                => new MissingBulkSearchRun(MissingBulkSearchOutcome.NotReached, []),
            // NoEntry comes from a scene's own row, and this command names only scenes the instance holds.
            SceneSearchOutcome.Declined or SceneSearchOutcome.NoEntry
                => new MissingBulkSearchRun(MissingBulkSearchOutcome.Declined, []),
            _ => throw new UnreachableException(),
        };
    }
}
