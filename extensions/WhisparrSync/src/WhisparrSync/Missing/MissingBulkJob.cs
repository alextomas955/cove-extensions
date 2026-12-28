using System.Diagnostics;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Missing;

/// <summary>
/// Which scenes of one studio or performer a run marks, and which way. <c>Selected</c> is null
/// where it marks every scene the tab lists under <c>TitleSearch</c> and <c>Filters</c>. Those are
/// read when the run starts, so what waits in the queue does not grow with the catalogue. A run that
/// excludes, or removes exclusions, always has the scenes selected. <c>LeavesOutCopies</c> is only
/// for a run that monitors: it leaves out the scenes whose file the library may have.
/// </summary>
internal sealed record MissingBulkBatch(
    WhisparrEntityKind Kind,
    int CoveId,
    MissingBulkVerb Verb,
    IReadOnlyList<string>? Selected = null,
    string? TitleSearch = null,
    string? Filters = null,
    bool LeavesOutCopies = false);

internal sealed class MissingBulkJob(SetupRecheck setup, SceneMarker marker)
{
    public const string JobId = "missing-bulk";

    public const string ListJobId = "missing-monitor-all";

    internal async Task RunAsync(MissingBulkBatch batch, IJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct).ConfigureAwait(false);

        var run = await marker.RunAsync(batch, checkedAddress, progress, ct).ConfigureAwait(false);

        new RunReport(SummaryOf(run, batch.Verb), run.Ending)
        {
            NothingWorked = run.NothingWorked,
        }.End(progress, ct);
    }

    internal static string SummaryOf(MissingBulkRun run, MissingBulkVerb verb)
    {
        var (did, state) = verb switch
        {
            MissingBulkVerb.Monitor => ("monitored", "monitored"),
            MissingBulkVerb.Unmonitor => ("unmonitored", "unmonitored"),
            MissingBulkVerb.Exclude => ("excluded", "excluded"),
            MissingBulkVerb.RemoveExclusion => ("removed from the exclusion list", "not excluded"),
            MissingBulkVerb.Search => throw new UnreachableException(),
            _ => throw new UnreachableException(),
        };

        return SummaryOf(run, did, state, $"Nothing was {did}.");
    }

    // For a job that monitored a studio or performer first. The job's line already says so, and
    // "Nothing was monitored" would deny it.
    internal static string SummaryAfterItsEntities(MissingBulkRun run)
        => SummaryOf(run, "monitored", "monitored", "No scenes were monitored.");

    private static string SummaryOf(MissingBulkRun run, string did, string state, string nothing)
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
            || (run.Outcome == MissingBulkRunOutcome.EverySceneFailed && run.Scenes[SceneRegistration.NotAdded] == run.Scenes.Failed))
        {
            return $"{nothing} {RunRefusal.SentenceFor(run.Refusal)}";
        }

        return SummaryCounts.Outcome(
                nothing,
                did,
                CountedNoun.Scene,
                run.Scenes[SceneRegistration.Registered] + run.Scenes[SceneRegistration.StillMonitored],
                run.Ending,
                (run.Scenes[SceneRegistration.AlreadyHeld], $"already {state}"),
                (run.Scenes[SceneRegistration.Excluded], "excluded in Whisparr"),
                (run.Scenes[SceneRegistration.NotHeld], SummaryCounts.NotInWhisparr),
                (run.Scenes[SceneRegistration.Refused], SummaryCounts.RefusedByWhisparr),
                (run.Scenes[SceneRegistration.Unanswered], SummaryCounts.NotConfirmed),
                (run.Scenes[SceneRegistration.NotAdded], SummaryCounts.NotAddedToWhisparr))
            + StillMonitored(run.Scenes[SceneRegistration.StillMonitored])
            + SummaryCounts.MayBeOwned(run.Scenes[SceneRegistration.MayBeOwned], "Monitor")
            + SummaryCounts.Unchecked(run.Unchecked)
            + (run.Scenes[SceneRegistration.NotAdded] > 0 && run.Refusal.Kind is not RefusalKind.None
                ? " " + RunRefusal.SentenceFor(run.Refusal)
                : string.Empty);
    }

    private static string StillMonitored(int count)
        => count switch
        {
            0 => string.Empty,
            1 => " Whisparr still monitors 1 scene and can download it.",
            _ => $" Whisparr still monitors {CountedNoun.Scene.Counted(count)} and can download them.",
        };
}
