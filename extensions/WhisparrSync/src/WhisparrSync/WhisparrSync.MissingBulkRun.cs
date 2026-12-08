using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Missing;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Cancellation is rethrown after the summary is written, so the host classifies the run as
    // cancelled while the reader is still told what it managed to mark. A run the instance refused
    // outright throws for the same reason, behind the cancellation so a stop stays a stop.
    private async Task RunMissingBulkAsync(
        MissingBulkBatch batch,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        MissingBulkRun run;
        try
        {
            run = await MissingBulkJob
                .RunAsync(
                    batch,
                    scopes,
                    (services, runCt) => ComposeSceneMarkAsync(
                        batch.Kind, batch.CoveId, batch.Verb, services, runCt),
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            // The run wrote to the instance, so what the catalogue held describes a state that has
            // moved. Left held, the page read after this run draws the flags from before it and the
            // reader sees their own gesture do nothing. A run that threw may have written first.
            ForgetHeldCatalogue(scopes);
        }

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task.
        var summary = MissingBulkJob.SummaryOf(run, batch.Verb);
        progress.Report(1d, summary);
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == MissingBulkRunOutcome.EverythingRefused)
        {
            throw new InvalidOperationException(summary);
        }
    }
}
