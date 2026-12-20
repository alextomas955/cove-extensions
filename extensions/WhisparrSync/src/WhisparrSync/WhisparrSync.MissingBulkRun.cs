using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Whisparr;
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
        if (batch.Verb == MissingBulkVerb.Search)
        {
            await RunMissingBulkSearchAsync(batch, scopes, progress, ct).ConfigureAwait(false);
            return;
        }

        MissingBulkRun run;
        try
        {
            run = await MissingBulkJob
                .RunAsync(
                    batch,
                    scopes,
                    (services, runCt) => ComposeSceneMarkAsync(
                        batch.Kind, batch.CoveId, batch.Verb, checkedAddress: null, services, runCt),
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

        var summary = MissingBulkJob.SummaryOf(run, batch.Verb);
        progress.SetSummary(summary);
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == MissingBulkRunOutcome.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (run.Outcome == MissingBulkRunOutcome.EverythingRefused)
        {
            throw new InvalidOperationException(summary);
        }
    }
}
