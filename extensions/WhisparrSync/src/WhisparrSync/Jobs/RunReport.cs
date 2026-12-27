using Cove.Core.Interfaces;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>How a run that a summary line reports came to its end.</summary>
internal enum RunEnding
{
    Reached,

    // A stop part way. What was done before it stands.
    Cancelled,

    // Whisparr stopped answering part way, so what came after was not sent.
    StoppedAnswering,
}

/// <summary>What a run says at its end, and which status Cove's job list gives it.</summary>
internal sealed record RunReport(string Summary, RunEnding Ending = RunEnding.Reached)
{
    // Work was left undone that no unit of the run carries.
    internal bool Unfinished { get; init; }

    // Everything the run tried failed, so it is not a job that completed.
    internal bool NothingWorked { get; init; }

    // Cove clears a summary when a unit starts, so the summary comes after the last unit. A stopped
    // run stays a stopped one, so the cancellation comes before any failure. A failed job shows the
    // message of what was thrown, and the pages read its summary, so both carry the reason.
    internal void End(IJobProgress progress, CancellationToken ct)
    {
        if (Unfinished)
        {
            ReportLinking(progress, JobUnitOutcome.Failed);
        }

        progress.SetSummary(Summary);
        ct.ThrowIfCancellationRequested();

        if (Ending is RunEnding.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (NothingWorked)
        {
            throw new InvalidOperationException(Summary);
        }
    }

    // The units are the one place where a completed job can say that it left something undone.
    internal static void ReportLinking(IJobProgress progress, JobUnitOutcome outcome)
    {
        using var unit = progress.StartUnit("linking");
        unit.Complete(outcome);
    }

    /// <summary>What a run throws that was kept from all of its work.</summary>
    internal static InvalidOperationException NothingDone(string reason, IJobProgress progress)
    {
        progress.SetSummary(reason);
        return new InvalidOperationException(reason);
    }

    /// <summary>The same for a run that adds scenes.</summary>
    internal static InvalidOperationException NothingAdded(Refusal refusal, IJobProgress progress)
        => NothingDone("Nothing was added. " + RunRefusal.SentenceFor(refusal), progress);
}
