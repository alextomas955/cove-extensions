using WhisparrSync.Jobs;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Library;

// What the count compares against is resolved at run start: the connected instance is a setting
// a person can change while a run is queued.
internal sealed class CountWhatWouldSyncJob(SyncCount count)
{
    internal const string JobId = "sync-preview";

    internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
    {
        if (await count.CountAsync(ct).ConfigureAwait(false) is { } counted)
        {
            new RunReport(SyncCount.SummaryOf(counted)).End(progress, ct);
        }
    }
}
