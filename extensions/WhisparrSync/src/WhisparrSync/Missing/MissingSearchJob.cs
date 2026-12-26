using System.Diagnostics;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Missing;

/// <summary>Which scenes of one studio or performer a run searches for.</summary>
internal sealed record MissingSearchBatch(
    WhisparrEntityKind Kind, int CoveId, IReadOnlyList<string> ProviderSceneIds);

/// <summary>Searches for the scenes a reader selected on the Missing tab.</summary>
internal sealed class MissingSearchJob(SetupRecheck setup, WhisparrTargets targets, HeldSceneRows held)
{
    // A run that sent nothing because Whisparr did not answer or declined is a failed one, and the
    // reader is told why. A stop propagates as a cancellation.
    //
    // A search Whisparr took and did not confirm is a failed unit for each scene: a scene reported as
    // done is one Cove knows is being searched for.
    internal async Task RunAsync(MissingSearchBatch batch, IJobProgress progress, CancellationToken ct)
    {
        MissingBulkSearchRun run;
        try
        {
            var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (refused is not null)
            {
                throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
            }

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
    private static void ReportUnits(MissingSearchBatch batch, MissingBulkSearchRun run, IJobProgress progress)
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

    // The command names the instance's own scene ids, and the selection carries the provider's, so
    // the entity's catalogue is read once to translate them. One command carries every scene, so each
    // is searched once. A scene the instance holds no row for has no id to name and is counted apart.
    // So is a scene on the exclusion list, which Whisparr would search for and download.
    private async Task<MissingBulkSearchRun> SearchSelectionAsync(
        MissingSearchBatch batch, string? checkedAddress, CancellationToken ct)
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

        var reading = await held.ReadAsync(batch.Kind, batch.CoveId, source, target, ct)
            .ConfigureAwait(false);
        if (reading.Value is not { } rows)
        {
            if (reading.Refusal.Kind is MonitorRefusalKind.InstanceHoldsNoSuchEntity)
            {
                return new MissingBulkSearchRun(MissingBulkSearchOutcome.NothingToSearch, [], selected.Count);
            }

            return reading.Refusal.Kind is MonitorRefusalKind.AnswerTooLargeToRead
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
