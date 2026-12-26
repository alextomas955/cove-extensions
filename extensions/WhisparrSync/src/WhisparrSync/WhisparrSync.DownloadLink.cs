using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Import;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Renaming;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Only a held setup reading is consulted, as a scan does: the job would refuse and send nothing.
    private static void StartLinkingDownloads(IServiceProvider services, RenamerFollowUp renamer)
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
            if (services.GetRequiredService<SetupReadingHold>().HeldNotReady)
            {
                renamer.WaitForSetup([]);
            }
            else
            {
                EnqueueDownloadLink(services.GetRequiredService<JobQueue>());
            }
        }
    }

    private static async Task ReadSetupForDownloadsAsync(
        SetupReadingHold setup, RenamerFollowUp renamer, CancellationToken ct)
    {
        if (renamer.WaitsForSetup
            && (await setup.ReadAsync(ct).ConfigureAwait(false)).View.Ready)
        {
            renamer.SetupIsReady();
        }
    }

    // A job still waiting to start takes what has arrived when it does, so no second one is enqueued.
    // Exclusive for the reason one scene's is.
    private static void EnqueueDownloadLink(JobQueue jobs)
        => jobs.EnqueueUnless<LinkDownloadsJob>(
            [JobStatus.Pending],
            ReflectOwnedJob.DownloadsJobId,
            "Link new downloads",
            (job, progress, ct) => job.RunAsync(progress, ct));

    // Renamer is told of the scenes that were linked and no others, because a rename of the rest would
    // make Whisparr lose the file. A video still without details is left out: the delivery that saves
    // them raises its update.
    //
    // The files are noted for the scan however the linking ends, because a file that could not be
    // linked still needs its previews. They are noted once every rename has finished, because the scan
    // reads their names when it starts.
    private sealed class LinkDownloadsJob(
        SceneLinking linking, ImportFollowUp followUp, CoveLibraryPort library)
    {
        internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
        {
            var downloads = followUp.Renamer.Take();
            var linked = new HashSet<int>();
            var answered = new HashSet<int>();
            var setupIsReady = true;
            try
            {
                setupIsReady = await linking.RunAsync(
                        [.. downloads.Select(download => new SceneToLink(
                            download.VideoId, download.RemoteId, download.FileId))],
                        (scene, handedOver) =>
                        {
                            answered.Add(scene.FileId!.Value);
                            if (handedOver)
                            {
                                linked.Add(scene.FileId.Value);
                            }
                        },
                        progress,
                        ct)
                    .ConfigureAwait(false) is null;
                if (setupIsReady)
                {
                    followUp.Renamer.SetupIsReady();
                }
                else
                {
                    followUp.Renamer.WaitForSetup(downloads);
                }
            }
            finally
            {
                if (setupIsReady && !ct.IsCancellationRequested)
                {
                    followUp.Renamer.Unanswered(
                        downloads.Where(download => !answered.Contains(download.FileId)));
                }

                foreach (var download in downloads)
                {
                    if (!ct.IsCancellationRequested
                        && download.TellRenamer
                        && linked.Contains(download.FileId)
                        && !await library.HasNoDetailsAsync(download.VideoId, CancellationToken.None)
                            .ConfigureAwait(false))
                    {
                        await followUp.Renamer.RaiseUpdatedAsync(download.VideoId).ConfigureAwait(false);
                    }
                }

                foreach (var download in downloads)
                {
                    followUp.Scan.Note(download.FileId);
                }
            }
        }
    }
}
