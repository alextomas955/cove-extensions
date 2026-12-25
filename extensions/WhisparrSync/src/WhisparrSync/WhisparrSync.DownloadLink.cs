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

    // The files are noted for the scan however the linking ends, because a file that could not be
    // linked still needs its previews.
    private async Task RunDownloadLinkAsync(
        IReadOnlyList<DownloadToLink> downloads,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        try
        {
            await RunSceneLinksAsync(
                    [.. downloads.Select(download => (download.VideoId, download.RemoteId))],
                    scopes,
                    _ => { },
                    progress,
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var scan = services.GetRequiredService<ImportFollowUp>().Scan;
                var library = services.GetRequiredService<ICoveLibraryPort>();
                foreach (var download in downloads)
                {
                    await scan.NoteImportedAsync(download.FileId, library, CancellationToken.None)
                        .ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }
    }
}
