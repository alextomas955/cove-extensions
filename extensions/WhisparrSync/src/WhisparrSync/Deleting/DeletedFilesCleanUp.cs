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
    OptionsStore options,
    DeletedFilesState state,
    InstanceCatalogueCache cache)
{
    /// <summary>
    /// Without <paramref name="readsLinks"/> only the scenes that Whisparr downloaded are handled, and
    /// the links stay for a later run. <paramref name="keepsOldLinksOf"/> answers whether Whisparr can still
    /// need the old links of a scene that a video in Cove has. Null asks Whisparr which files it records.
    /// </summary>
    internal async Task<LinkRun> RunAsync(
        LinkTarget target,
        bool readsLinks,
        Func<string, bool>? keepsOldLinksOf,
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
                        (await options.LoadAsync(ct).ConfigureAwait(false)).DeletedFileBehavior,
                        tally);
                    var filesStillLeaving = await downloads
                        .TellAsync(target, scenes, tally, progress, ct).ConfigureAwait(false);
                    var linksLeft = !readsLinks
                        || await links.CleanAsync(target, scenes, keepsOldLinksOf, tally, ct).ConfigureAwait(false);
                    finished = !filesStillLeaving && !linksLeft && tally.Total.ScenesNotChanged == 0;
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
