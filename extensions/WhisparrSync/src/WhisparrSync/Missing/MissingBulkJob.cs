using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Missing;

/// <summary>Which scenes of one studio or performer a run marks, and which way.</summary>
/// <remarks>
/// <c>Selected</c> is null where the run marks every scene the tab lists under <c>TitleSearch</c> and
/// <c>Filters</c>. Those are read when the run starts, so what waits in the queue does not grow with the
/// catalogue.
/// </remarks>
internal sealed record MissingBulkBatch(
    WhisparrEntityKind Kind,
    int CoveId,
    MissingBulkVerb Verb,
    IReadOnlyList<string>? Selected = null,
    string? TitleSearch = null,
    string? Filters = null);

/// <summary>Monitors or unmonitors scenes of the Missing tab.</summary>
internal sealed class MissingBulkJob(SetupRecheck setup, SceneMarker marker)
{
    /// <summary>The id of a job over the scenes a reader selected.</summary>
    public const string JobId = "missing-bulk";

    /// <summary>The id of a job over every scene the tab lists.</summary>
    public const string ListJobId = "missing-monitor-all";

    internal async Task RunAsync(MissingBulkBatch batch, IJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        var run = await marker.RunAsync(batch, checkedAddress, progress, ct).ConfigureAwait(false);

        new RunReport(SummaryOf(run, batch.Verb), run.Ending)
        {
            NothingWorked = run.NothingWorked,
        }.End(progress, ct);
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
}
