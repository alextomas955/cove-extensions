using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

internal enum RunEnding
{
    Reached,

    Cancelled,

    // Whisparr stopped answering part way, so what came after was not sent.
    StoppedAnswering,
}

internal sealed record RunReport(string Summary, RunEnding Ending = RunEnding.Reached)
{
    // Work was left undone that no unit of the run carries.
    internal bool Unfinished { get; init; }

    // Everything the run tried failed.
    internal bool NothingWorked { get; init; }

    // Cove clears a summary when a unit starts, so the summary comes after the last unit. The
    // cancellation comes before any failure, so a stopped run stays a stopped one. Once units have
    // run, a job without a summary gets Cove's own count of them as one, and the pages show that in
    // place of the error. So a run in which nothing worked states its reason in both.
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

    // Whatever was done before a stop stands, so the caller keeps its counts outside the work.
    internal static async Task<RunEnding> EndingOfAsync(Func<Task> work, CancellationToken ct)
    {
        try
        {
            await work().ConfigureAwait(false);
            return RunEnding.Reached;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return RunEnding.Cancelled;
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return RunEnding.StoppedAnswering;
        }
    }

    // The units are the one place where a completed job can say that it left something undone.
    internal static void ReportLinking(IJobProgress progress, JobUnitOutcome outcome)
    {
        using var unit = progress.StartUnit("linking");
        unit.Complete(outcome);
    }

    // For a job that stops before its first unit. It sets no summary, because Cove's job card shows the
    // summary and the error, and the pages read the error. The report removes the last progress line.
    internal static InvalidOperationException NothingDone(string reason, IJobProgress progress)
    {
        progress.Report(0d);
        return new InvalidOperationException(reason);
    }

    internal static InvalidOperationException NothingAdded(Refusal refusal, IJobProgress progress)
        => NothingDone("Nothing was added. " + RunRefusal.SentenceFor(refusal), progress);
}
