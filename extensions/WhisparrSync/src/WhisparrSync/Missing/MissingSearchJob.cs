using System.Diagnostics;
using System.Globalization;
using Cove.Core.Auth;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Missing;

internal sealed record MissingSearchBatch(
    WhisparrEntityKind Kind, int CoveId, IReadOnlyList<string> ProviderSceneIds)
{
    // The account that pressed the control, and null where the request carried none.
    internal required CovePrincipal? Caller { get; init; }
}

internal enum MissingBulkSearchOutcome
{
    // Whisparr took the one command, and reading it back by its id confirmed it.
    Searching,

    // Whisparr took the one command, and reading it back by its id did not confirm it.
    Unconfirmed,

    // Every selected scene has no Whisparr entry, is excluded or may be in the library, so the
    // command had no scene to name.
    NothingToSearch,

    // The run was refused before the command, and the run's refusal says why.
    NotStarted,

    // The scenes Whisparr holds, or the ones it excludes, could not be read, so no command was
    // sent.
    ScenesNotRead,

    // The command produced no answer.
    NotReached,

    // Whisparr answered and did not take the command.
    Declined,
}

// Searched holds the provider ids the command named, so each scene's unit reports its own outcome.
// It is bounded by the selection one request carries.
internal sealed record MissingBulkSearchRun(
    MissingBulkSearchOutcome Outcome,
    IReadOnlyCollection<string> Searched,
    int WithoutAnEntry = 0,
    int Excluded = 0,
    int MayBeOwned = 0,
    Refusal Refusal = default)
{
    // How many of the searched scenes were not looked for in the library, and the source that did not
    // send their fingerprints.
    internal (int Count, string? NotAnsweredBy) Unchecked { get; init; }

    internal static MissingBulkSearchRun NotStarted(Refusal refusal)
        => new(MissingBulkSearchOutcome.NotStarted, [], Refusal: refusal);
}

internal sealed class MissingSearchJob(
    SetupRecheck setup, WhisparrTargets targets, HeldSceneRows held, OwnedCopies copies)
{
    // A search Whisparr took and did not confirm is a failed unit for each scene: a scene reported
    // as done is one Cove knows is being searched for.
    internal async Task RunAsync(MissingSearchBatch batch, IJobProgress progress, CancellationToken ct)
    {
        MissingBulkSearchRun run;
        try
        {
            var checkedAddress = await setup.RequireForSearchAsync(batch.Caller, progress, ct).ConfigureAwait(false);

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

        new RunReport(SummaryOf(run, batch.Caller))
        {
            NothingWorked = run.Outcome is MissingBulkSearchOutcome.NotStarted
                or MissingBulkSearchOutcome.ScenesNotRead
                or MissingBulkSearchOutcome.NotReached
                or MissingBulkSearchOutcome.Declined,
        }.End(progress, ct);
    }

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

    // The command names Whisparr's own scene ids, and the selection carries the provider's, so the
    // entity's catalogue is read once to translate them. A scene on the exclusion list is left out,
    // because Whisparr would search for it and download it.
    private async Task<MissingBulkSearchRun> SearchSelectionAsync(
        MissingSearchBatch batch, string? checkedAddress, CancellationToken ct)
    {
        List<string> selected = [.. batch.ProviderSceneIds.Distinct(StringComparer.Ordinal)];

        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target)
        {
            return MissingBulkSearchRun.NotStarted(RefusalKind.NotConfigured);
        }

        if (target.Source is not { } source)
        {
            return MissingBulkSearchRun.NotStarted(target.SourceRefusal);
        }

        var reading = await held.ReadAsync(batch.Kind, batch.CoveId, source, target, ct)
            .ConfigureAwait(false);
        if (reading.Value is not { } rows)
        {
            if (reading.Refusal.Kind is RefusalKind.InstanceHoldsNoSuchEntity)
            {
                return new MissingBulkSearchRun(MissingBulkSearchOutcome.NothingToSearch, [], selected.Count);
            }

            return reading.Refusal.Kind is RefusalKind.AnswerTooLargeToRead
                ? MissingBulkSearchRun.NotStarted(RefusalKind.AnswerTooLargeToRead)
                : new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []);
        }

        List<string> known = [.. selected.Where(rows.ContainsKey)];
        List<CheckedBatch> batches = [];
        await foreach (var batched in copies.InBatchesAsync(source, known, _ => true, ct).ConfigureAwait(false))
        {
            batches.Add(batched);
        }

        // Read last: the user can exclude a scene while the source is asked for the fingerprints.
        var exclusions = await target.Instance.ReduceExclusionsAsync(selected, ct).ConfigureAwait(false);
        if (exclusions.Value is not { } listed)
        {
            return new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []);
        }

        List<string> wanted = [.. known.Where(providerSceneId => !listed.Contains(providerSceneId))];
        List<string> searched = [.. wanted.Except(batches.SelectMany(batched => batched.Copies))];
        var notAnswered = batches.Where(batched => batched.NotAnsweredBy is not null).ToList();

        var counted = new MissingBulkSearchRun(
            MissingBulkSearchOutcome.NothingToSearch,
            [],
            selected.Count - known.Count,
            known.Count - wanted.Count,
            wanted.Count - searched.Count)
        {
            Unchecked = (
                searched.Intersect(notAnswered.SelectMany(batched => batched.Scenes)).Count(),
                notAnswered.FirstOrDefault()?.NotAnsweredBy),
        };
        if (searched.Count == 0)
        {
            return counted;
        }

        List<int> named =
            [.. searched.Select(providerSceneId => rows[providerSceneId].InstanceSceneId).OfType<int>()];
        return await SceneSearch.SearchConfirmedAsync(target, named, ct).ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed
                => counted with { Outcome = MissingBulkSearchOutcome.Searching, Searched = searched },
            SceneSearchOutcome.Unconfirmed
                => counted with { Outcome = MissingBulkSearchOutcome.Unconfirmed, Searched = searched },
            SceneSearchOutcome.DidNotReach
                => new MissingBulkSearchRun(MissingBulkSearchOutcome.NotReached, []),
            // NoEntry comes from a scene's own row, and this command names only scenes Whisparr
            // holds.
            SceneSearchOutcome.Declined or SceneSearchOutcome.NoEntry
                => new MissingBulkSearchRun(MissingBulkSearchOutcome.Declined, []),
            SceneSearchOutcome.DownloadsPaused => MissingBulkSearchRun.NotStarted(RefusalKind.DownloadsPaused),
            _ => throw new UnreachableException(),
        };
    }

    private static string SummaryOf(MissingBulkSearchRun run, CovePrincipal? caller)
        => run.Outcome switch
        {
            MissingBulkSearchOutcome.Searching => SummaryCounts.SearchStarted(
                CountedNoun.Scene.Counted(run.Searched.Count), RunEnding.Reached) + Skipped(run),
            MissingBulkSearchOutcome.Unconfirmed => SummaryCounts.SearchNotConfirmed + Skipped(run),
            MissingBulkSearchOutcome.NothingToSearch when run.Excluded > 0 || run.MayBeOwned > 0
                => "Nothing was searched." + Skipped(run),
            MissingBulkSearchOutcome.NothingToSearch
                => SummaryCounts.Outcome(
                    "searched",
                    CountedNoun.Scene,
                    0,
                    RunEnding.Reached,
                    (run.WithoutAnEntry, SummaryCounts.NotInWhisparr)),
            MissingBulkSearchOutcome.ScenesNotRead => "Nothing was searched. " + RunRefusal.ScenesNotRead,
            MissingBulkSearchOutcome.NotStarted when run.Refusal.Kind is RefusalKind.DownloadsPaused
                => RunRefusal.SearchWhilePaused(caller),
            MissingBulkSearchOutcome.NotStarted
                => "Nothing was searched. " + RunRefusal.SentenceFor(run.Refusal),
            MissingBulkSearchOutcome.NotReached
                => "Nothing was searched. " + RunRefusal.SentenceFor(RefusalKind.DidNotReachWhisparr),
            MissingBulkSearchOutcome.Declined
                => "Nothing was searched. Whisparr refused the search. " + RunRefusal.ReasonIsInItsLog,
            _ => throw new UnreachableException(),
        };

    private static string Skipped(MissingBulkSearchRun run)
        => WithoutAnEntry(run.WithoutAnEntry)
            + Excluded(run.Excluded)
            + SummaryCounts.MayBeOwned(run.MayBeOwned, "Search")
            + SummaryCounts.Unchecked(run.Unchecked);

    private static string Excluded(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " 1 skipped because it is excluded in Whisparr.",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count:N0} skipped because they are excluded in Whisparr."),
        };

    private static string WithoutAnEntry(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " 1 skipped because Whisparr does not have it.",
            _ => string.Create(
                CultureInfo.InvariantCulture,
                $" {count:N0} skipped because Whisparr does not have them."),
        };
}
