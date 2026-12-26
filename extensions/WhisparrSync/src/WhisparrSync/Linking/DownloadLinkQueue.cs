using Cove.Core.Interfaces;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;

namespace WhisparrSync.Linking;

/// <summary>Starts the job that links what Whisparr has just downloaded.</summary>
internal sealed class DownloadLinkQueue(RenamerFollowUp renamer, SetupReadingHold setup, JobQueue jobs)
{
    // Only a held setup reading is consulted, as a scan does: the job would refuse and send nothing.
    internal void StartLinking()
    {
        if (!renamer.AnyToLink)
        {
            return;
        }

        if (!renamer.IsActive)
        {
            renamer.LeaveToTheScan();
        }
        else if (!renamer.WaitsForSetup)
        {
            if (setup.HeldNotReady)
            {
                renamer.WaitForSetup([]);
            }
            else
            {
                Enqueue();
            }
        }
    }

    internal async Task ReadSetupAsync(CancellationToken ct)
    {
        if (renamer.WaitsForSetup
            && (await setup.ReadAsync(ct).ConfigureAwait(false)).View.Ready)
        {
            renamer.SetupIsReady();
        }
    }

    // A job still waiting to start takes what has arrived when it does, so no second one is enqueued.
    // Exclusive for the reason one scene's is.
    private void Enqueue()
        => jobs.EnqueueUnless<LinkDownloadsJob>(
            [JobStatus.Pending],
            ReflectOwnedJob.DownloadsJobId,
            "Link new downloads",
            (job, progress, ct) => job.RunAsync(progress, ct));
}
