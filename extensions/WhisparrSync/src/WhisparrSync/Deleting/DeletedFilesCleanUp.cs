using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Deleting;

/// <summary>
/// Tells Whisparr about each scene whose file left the library and that no video in Cove has any
/// more. Whisparr downloads a monitored scene again once its file is gone.
/// </summary>
internal sealed class DeletedFilesCleanUp(
    DeletedDownloads downloads,
    DownloadedMoviePort movies,
    FilesLeavingTheDisk leaving,
    OptionsStore options,
    DeletedFilesState state,
    InstanceCatalogueCache cache)
{
    internal async Task<LinkRun> RunAsync(LinkTarget target, IJobProgress progress, CancellationToken ct)
    {
        var tally = new LinkTally();
        var finished = false;
        state.Take();
        try
        {
            var ending = await RunReport.EndingOfAsync(
                async () =>
                {
                    var scenes = new DeletedScenes(
                        target.Whisparr,
                        movies,
                        (await options.LoadAsync(ct).ConfigureAwait(false)).DeletedFileBehavior,
                        tally);
                    var filesStillLeaving = await leaving.AnyLeftAfterWaitAsync(ct).ConfigureAwait(false);
                    await downloads.TellAsync(target, scenes, tally, progress, ct).ConfigureAwait(false);
                    finished = !filesStillLeaving && tally.Total.NotChanged == 0;
                },
                ct).ConfigureAwait(false);
            return tally.Total with { Ending = ending };
        }
        finally
        {
            // Left held, the Missing tab would show the flags from before this run. A change that
            // Whisparr did not confirm can have taken effect.
            cache.Forget();
            if (!finished)
            {
                state.Leave();
            }
        }
    }
}
