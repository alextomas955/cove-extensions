using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Deleting;

/// <summary>
/// Tells Whisparr about each scene whose file left the library and that no video in Cove has any
/// more, and takes back the links to such files. Whisparr downloads a monitored scene again once its
/// file is gone.
/// </summary>
internal sealed class DeletedFilesCleanUp(
    DeletedDownloads downloads,
    DeletedFileLinks links,
    DownloadedMoviePort movies,
    OptionsStore options,
    DeletedFilesState state,
    InstanceCatalogueCache cache)
{
    /// <summary>Has the end of the next scan start a clean-up.</summary>
    internal void LeaveForTheNextScan() => state.Leave();

    /// <summary>
    /// Without <paramref name="readsLinks"/> only the scenes that Whisparr downloaded are handled, and
    /// the links stay for a later run.
    /// </summary>
    internal async Task<LinkRun> RunAsync(
        LinkTarget target,
        bool readsLinks,
        IJobProgress progress,
        CancellationToken ct)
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
                    var filesStillLeaving = await downloads
                        .TellAsync(target, scenes, tally, progress, ct).ConfigureAwait(false);
                    var linksLeft = !readsLinks
                        || await links.CleanAsync(target, scenes, tally, ct).ConfigureAwait(false);
                    finished = !filesStillLeaving && !linksLeft && tally.Total.NotChanged == 0;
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
