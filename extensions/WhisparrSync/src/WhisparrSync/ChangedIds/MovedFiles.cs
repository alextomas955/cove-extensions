using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// Tells Whisparr of each video whose ID changed or whose file has another place or name now.
/// </summary>
internal sealed class MovedFiles(
    MovedScenes scenes, MovedMovies movies, LinkAiming aiming, ChangedIdsState state, InstanceCatalogueCache cache)
{
    internal async Task<LinkRun> MoveAsync(LinkTarget target, CancellationToken ct)
    {
        state.Take();
        var end = SceneLeft.Done;
        var run = LinkRun.RootsUnread;
        try
        {
            run = await aiming.RunAsync(
                target,
                async pass =>
                {
                    end = await scenes.MoveEachAsync(pass, ct).ConfigureAwait(false);
                    var ofMovies = await movies.MoveEachAsync(pass, ct).ConfigureAwait(false);
                    end = ofMovies > end ? ofMovies : end;
                },
                ct).ConfigureAwait(false);
            return run;
        }
        finally
        {
            // Left held, the Missing tab would show the flags from before this run.
            cache.Forget();
            if (end is SceneLeft.Unanswered || run.RootsCouldNotBeRead || run.Ending is not RunEnding.Reached)
            {
                state.WaitForWhisparr();
            }
            else if (end is SceneLeft.Later)
            {
                state.Leave();
            }
        }
    }
}
