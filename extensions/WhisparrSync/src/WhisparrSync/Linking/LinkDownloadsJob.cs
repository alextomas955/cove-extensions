using WhisparrSync.Import;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

// Renamer is told of the scenes that were linked and no others, because a rename of the rest would
// make Whisparr lose the file. A video still without details is left out: the delivery that saves
// them raises its update.
//
// The files are noted for the scan however the linking ends, because a file that could not be
// linked still needs its previews. They are noted once every rename has finished, because the scan
// reads their names when it starts.
internal sealed class LinkDownloadsJob(
    SceneLinking linking, ImportFollowUp followUp, CoveLibraryPort library)
{
    internal const string JobId = "link-new-downloads";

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
                        answered.Add(scene.CoveId);
                        if (handedOver)
                        {
                            linked.Add(scene.CoveId);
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
                    downloads.Where(download => !answered.Contains(download.VideoId)));
            }

            foreach (var download in downloads)
            {
                if (!ct.IsCancellationRequested
                    && download.TellRenamer
                    && linked.Contains(download.VideoId)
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
