using System.Diagnostics;
using Cove.Core.Interfaces;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Missing;

/// <summary>Which scenes one enqueued selection is about, and what to do with them.</summary>
internal sealed record MissingBulkBatch(
    WhisparrEntityKind Kind,
    int CoveId,
    IReadOnlyList<string> ProviderSceneIds,
    MissingBulkVerb Verb);

internal enum MissingBulkRunOutcome
{
    Completed,

    NothingToMark,

    // Every scene the run offered failed, so nothing was marked and the run is not a completion.
    EverySceneFailed,

    // The run was refused before its first scene, so it offered none.
    NotStarted,

    // A stop part way. What was marked before it stays marked.
    Cancelled,

    // The list of scenes the run works from could not be read whole, so it offered nothing.
    ScenesNotRead,

    // Whisparr stopped answering part way, so the scenes after it were not offered.
    StoppedAnswering,
}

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

// Counts only: a member listing the identifiers would grow with the selection. Refusal is why the run
// did not start, or why it added none of the NotAdded scenes. It is None beside a NotAdded count
// where the sum of several runs has more than one reason.
internal sealed record MissingBulkRun(
    MissingBulkRunOutcome Outcome,
    int Marked = 0,
    int AlreadyHeld = 0,
    int Refused = 0,
    int Excluded = 0,
    int Unanswered = 0,
    int NotHeld = 0,
    int NotAdded = 0,
    Refusal Refusal = default)
{
    internal int Failed => Refused + Unanswered + NotAdded;

    internal RunEnding Ending
        => Outcome switch
        {
            MissingBulkRunOutcome.Cancelled => RunEnding.Cancelled,
            MissingBulkRunOutcome.StoppedAnswering => RunEnding.StoppedAnswering,
            MissingBulkRunOutcome.Completed
                or MissingBulkRunOutcome.NothingToMark
                or MissingBulkRunOutcome.EverySceneFailed
                or MissingBulkRunOutcome.NotStarted
                or MissingBulkRunOutcome.ScenesNotRead => RunEnding.Reached,
            _ => throw new UnreachableException(),
        };

    // No scene was marked, because each one failed or because the run was kept from starting.
    internal bool NothingWorked
        => Outcome is MissingBulkRunOutcome.EverySceneFailed
            or MissingBulkRunOutcome.NotStarted
            or MissingBulkRunOutcome.ScenesNotRead;

    internal static MissingBulkRun NotStarted(Refusal refusal)
        => new(MissingBulkRunOutcome.NotStarted, Refusal: refusal);
}

// The counts one marking run keeps and the rule that reads its outcome off them, shared by the
// selection run and the whole-catalogue run because both report through one result type.
internal sealed class MissingBulkTally(Refusal addRefusal)
{
    private readonly RegistrationTally _counts = new();
    private int _offered;

    internal async Task<JobUnitOutcome> OfferAsync(
        string providerSceneId,
        Func<string, CancellationToken, Task<SceneRegistration>> mark,
        CancellationToken ct)
    {
        _offered++;

        var registration = await mark(providerSceneId, ct).ConfigureAwait(false);
        _counts.Record(registration);
        return SyncLibraryPlanner.OutcomeFor(registration);
    }

    internal MissingBulkRun StoppedAs(MissingBulkRunOutcome outcome)
        => new(
            outcome,
            _counts.Registered,
            _counts.AlreadyHeld,
            _counts.Refused,
            _counts.Excluded,
            _counts.Unanswered,
            _counts.NotHeld,
            _counts.NotAdded,
            addRefusal);

    internal MissingBulkRun Finished()
    {
        var run = StoppedAs(MissingBulkRunOutcome.Completed);
        return run.Failed == _offered
            ? run with { Outcome = MissingBulkRunOutcome.EverySceneFailed }
            : run;
    }
}

/// <summary>The bulk marking job's id and the scene loop a marking run goes through.</summary>
internal static class MissingBulkJob
{
    public const string JobId = "missing-bulk";

    // A set that could not be derived whole marks nothing, and the run reports why. Marking part of
    // it would report a completed run over a set that was never whole, and under an unread
    // exclusion list the set carries the scenes the reader excluded.
    internal static async Task<MissingBulkRun> RunAsync(
        Func<CancellationToken, Task<SceneMarking>> aiming,
        Func<CancellationToken, Task<IReadOnlyList<string>?>> readScenes,
        IJobProgress? progress,
        CancellationToken ct)
    {
        try
        {
            var marking = await aiming(ct).ConfigureAwait(false);
            if (marking.Mark is not { } mark)
            {
                return marking.Instead;
            }

            return await readScenes(ct).ConfigureAwait(false) is { } providerSceneIds
                ? await MarkAsync(providerSceneIds, mark, marking.Refusal, progress, ct).ConfigureAwait(false)
                : new MissingBulkRun(MissingBulkRunOutcome.ScenesNotRead);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new MissingBulkRun(MissingBulkRunOutcome.Cancelled);
        }
    }

    // Counts, never a list of scenes: the sentence must not grow with the selection.
    /// <summary>The one line the run reports, naming the verb it carried out.</summary>
    internal static string SummaryOf(MissingBulkRun run, MissingBulkVerb verb)
    {
        var did = verb == MissingBulkVerb.Monitor ? "monitored" : "unmonitored";

        return SummaryOf(run, did, $"Nothing was {did}.");
    }

    // For a job that monitored a studio or performer first. The job's line already says so, and
    // "Nothing was monitored" would deny it.
    internal static string SummaryAfterItsEntities(MissingBulkRun run)
        => SummaryOf(run, "monitored", "No scenes were monitored.");

    private static string SummaryOf(MissingBulkRun run, string did, string nothing)
    {
        if (run.Outcome == MissingBulkRunOutcome.NothingToMark)
        {
            return $"{nothing} Cove found no scene to send to Whisparr.";
        }

        if (run.Outcome == MissingBulkRunOutcome.ScenesNotRead)
        {
            return $"{nothing} {RunRefusal.ScenesNotRead}";
        }

        if (run.Outcome == MissingBulkRunOutcome.NotStarted
            || (run.Outcome == MissingBulkRunOutcome.EverySceneFailed && run.NotAdded == run.Failed))
        {
            return $"{nothing} {RunRefusal.SentenceFor(run.Refusal)}";
        }

        return SummaryCounts.Outcome(
                nothing,
                did,
                CountedNoun.Scene,
                run.Marked,
                run.Ending,
                (run.AlreadyHeld, $"already {did}"),
                (run.Excluded, "excluded in Whisparr"),
                (run.NotHeld, SummaryCounts.NotInWhisparr),
                (run.Refused, SummaryCounts.RefusedByWhisparr),
                (run.Unanswered, SummaryCounts.NotConfirmed),
                (run.NotAdded, SummaryCounts.NotAddedToWhisparr))
            + (run.NotAdded > 0 && run.Refusal.Kind is not MonitorRefusalKind.None
                ? " " + RunRefusal.SentenceFor(run.Refusal)
                : string.Empty);
    }

    // Repeats are dropped before any request: a page's selection can carry one identifier twice,
    // and offering it twice issues two adds.
    //
    // A stop classifies as cancelled, not failed: what was already marked is in the instance's
    // catalogue and there is nothing to undo.
    //
    // progress is null where the marking is one step of a run that reports units of its own. The host
    // takes one declared count, before the first unit.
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
            return Untaken;
        }

        var tally = new MissingBulkTally(addRefusal);

        try
        {
            progress?.DeclareUnitCount(scenes.Count);
            foreach (var providerSceneId in scenes)
            {
                ct.ThrowIfCancellationRequested();
                using var unit = progress?.StartUnit(providerSceneId);
                var outcome = await tally.OfferAsync(providerSceneId, mark, ct).ConfigureAwait(false);
                unit?.Complete(outcome);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return tally.StoppedAs(MissingBulkRunOutcome.Cancelled);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return tally.StoppedAs(MissingBulkRunOutcome.StoppedAnswering);
        }

        return tally.Finished();
    }

    internal static MissingBulkRun Untaken { get; } =
        new(MissingBulkRunOutcome.NothingToMark);
}
