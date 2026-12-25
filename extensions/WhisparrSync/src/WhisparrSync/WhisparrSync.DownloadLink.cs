using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Import;
using WhisparrSync.Monitoring;
using WhisparrSync.Renaming;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // One job for the batch, and exclusive for the reason one scene's is.
    internal void EnqueueDownloadLink(
        IServiceScopeFactory scopes, IReadOnlyList<DownloadToLink> downloads)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<IJobService>().Enqueue(
            OwnJobTypePrefix + ReflectOwnedJob.JobId,
            $"[{Name}] Link new downloads",
            (progress, ct) => RunDownloadLinkAsync(downloads, scopes, progress, ct),
            exclusive: true);
    }

    // Renamer is told of the scenes that were linked and no others, because a rename of the rest would
    // make Whisparr lose the file. A video still without details is left out: the delivery that saves
    // them raises its update.
    //
    // The files are noted for the scan however the linking ends, because a file that could not be
    // linked still needs its previews. They are noted once every rename has finished, because the scan
    // reads their names when it starts.
    private async Task RunDownloadLinkAsync(
        IReadOnlyList<DownloadToLink> downloads,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var linked = new HashSet<int>();
        try
        {
            await RunSceneLinksAsync(
                    [.. downloads.Select(download => new SceneToLink(
                        download.VideoId, download.RemoteId, download.FileId))],
                    scopes,
                    scene => linked.Add(scene.FileId!.Value),
                    progress,
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var followUp = services.GetRequiredService<ImportFollowUp>();
                var library = services.GetRequiredService<ICoveLibraryPort>();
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
            }).ConfigureAwait(false);
        }
    }
}
