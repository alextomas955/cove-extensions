using WhisparrSync.Import;
using WhisparrSync.Renaming;
using WhisparrSync.Research;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

// Renamer is told only of the scenes that were linked, because Whisparr loses the file of any other
// that Renamer moves to another folder. A video still without details is left out: the delivery that
// saves them raises its update.
//
// The files are noted for the scan however the linking ends, because they still need previews. They
// are noted once every rename has finished, because the scan reads their names when it starts. A linked
// one is stored as linked, so that Cove's Research may change its video from then on.
internal sealed class LinkDownloadsJob(
    SceneLinking linking,
    DownloadsToLink toLink,
    RenamerPresence renamer,
    FollowUpScanCoalescer scan,
    VideoDetailsPort videos,
    FilesToResearch toResearch)
{
    internal const string JobId = "link-new-downloads";

    internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
    {
        var downloads = toLink.Take();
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
                toLink.SetupIsReady();
            }
            else
            {
                toLink.WaitForSetup(downloads);
            }
        }
        finally
        {
            if (setupIsReady && !ct.IsCancellationRequested)
            {
                toLink.Unanswered(
                    downloads.Where(download => !answered.Contains(download.VideoId)));
            }

            foreach (var download in downloads)
            {
                if (!ct.IsCancellationRequested
                    && download.TellRenamer
                    && linked.Contains(download.VideoId)
                    && !await videos.HasNoDetailsAsync(download.VideoId, CancellationToken.None)
                        .ConfigureAwait(false))
                {
                    await renamer.RaiseUpdatedAsync(download.VideoId).ConfigureAwait(false);
                }
            }

            foreach (var download in downloads)
            {
                scan.Note(download.FileId);
            }

            foreach (var download in downloads.Where(download => linked.Contains(download.VideoId)))
            {
                await toResearch.NoteAsync(download.FileId, sceneToLink: null, CancellationToken.None)
                    .ConfigureAwait(false);
            }

            toLink.Ended(downloads.Where(
                download => !ct.IsCancellationRequested || linked.Contains(download.VideoId)));
        }
    }
}
