using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Syncing;

// The connected Whisparr is resolved when the run starts, because the user can change it while the
// run is queued.
internal sealed class CountWhatWouldSyncJob(SyncCount count)
{
    internal const string JobId = "sync-preview";

    internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
    {
        try
        {
            var counted = await count.CountAsync(progress, ct).ConfigureAwait(false)
                ?? throw RunReport.NothingDone(
                    SyncCount.NothingCompared + RunRefusal.SentenceFor(RefusalKind.NotConfigured), progress);

            new RunReport(SyncCount.SummaryOf(counted)).End(progress, ct);
        }
        catch when (!ct.IsCancellationRequested)
        {
            await count.HoldFailureAsync().ConfigureAwait(false);
            throw;
        }
    }
}
