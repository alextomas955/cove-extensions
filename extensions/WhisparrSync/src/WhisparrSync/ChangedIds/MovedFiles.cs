using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.ChangedIds;

/// <summary>The movies are counted apart, because a library sync links the files of the scenes again.</summary>
internal sealed record MovedFilesRun(LinkRun Movies, LinkRun Scenes)
{
    internal LinkRun Whole => Movies.Plus(Scenes);

    /// <summary>For a sync, which goes on with the library where this ended early.</summary>
    internal LinkRun InASync => (Movies with { Ending = RunEnding.Reached }).Plus(Scenes.OfOldScenes);
}

/// <summary>
/// Tells Whisparr of each video whose ID changed or whose file has another place or name now.
/// </summary>
internal sealed class MovedFiles(
    MovedScenes scenes, MovedMovies movies, LinkAiming aiming, ChangedIdsState state, InstanceCatalogueCache cache)
{
    internal async Task<MovedFilesRun> MoveAsync(LinkTarget target, IJobProgress progress, CancellationToken ct)
    {
        state.Take();
        var end = SceneLeft.Done;
        var run = LinkRun.RootsUnread;
        try
        {
            // The movies first, because many scenes are not moved together while a movie waits.
            var ofMovies = await RunAsync(movies.MoveEachAsync).ConfigureAwait(false);
            var ofScenes = ofMovies is { RootsCouldNotBeRead: false, Ending: RunEnding.Reached }
                ? await RunAsync(scenes.MoveEachAsync).ConfigureAwait(false)
                : new LinkRun();
            var moved = new MovedFilesRun(ofMovies, ofScenes);
            run = moved.Whole;
            return moved;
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

        Task<LinkRun> RunAsync(Func<LinkPass, CancellationToken, Task<SceneLeft>> moveEach)
            => aiming.RunAsync(
                target,
                async pass =>
                {
                    var left = await moveEach(pass with { Progress = progress }, ct).ConfigureAwait(false);
                    end = left > end ? left : end;
                },
                ct);
    }
}
