using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// Gives the files of each video whose ID changed to its new scene in Whisparr, and takes them from the old
/// one.
/// </summary>
internal sealed class MovedFiles(
    ChangedIdPort changed,
    VideoFileGiving giving,
    OldScenes oldScenes,
    LinkAiming aiming,
    ChangedIdsState state,
    InstanceCatalogueCache cache)
{
    /// <param name="target">Where the files are moved.</param>
    /// <param name="afterALibraryWalk">Whether a walk has just given every scene its files. Whisparr can still
    /// be importing them, and would import a file given twice a second time. The walk did not link a video for
    /// the ID that it got after its turn, so such a video is left to a job.</param>
    /// <param name="ct">Stops the run.</param>
    internal async Task<LinkRun> MoveAsync(LinkTarget target, bool afterALibraryWalk, CancellationToken ct)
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
                    await changed.ForgetDeletedVideosAsync(ct).ConfigureAwait(false);
                    await foreach (var video in changed.ReadAsync(target.Source, videoId: null, ct)
                        .ConfigureAwait(false))
                    {
                        pass.Whisparr.Unanswered.ThrowIfStopped();
                        if (afterALibraryWalk && !await changed.IsLinkedAsync(video, ct).ConfigureAwait(false))
                        {
                            end = SceneLeft.Unanswered;
                            continue;
                        }

                        end = LastOf(
                            end, await MoveAsync(pass, video, afterALibraryWalk, ct).ConfigureAwait(false));
                    }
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

    // What was noted of the old scene goes last, because it is what a later run starts from.
    private async Task<SceneLeft> MoveAsync(
        LinkPass pass, ChangedId video, bool afterALibraryWalk, CancellationToken ct)
    {
        // The user can change the ID again at any time, also before this video has its turn.
        if (!await changed.IsCurrentAsync(video, ct).ConfigureAwait(false))
        {
            return SceneLeft.Unanswered;
        }

        var isGiven = afterALibraryWalk
            || await giving.GiveAsync(pass, video.VideoId, video.RemoteId, ct).ConfigureAwait(false)
                is not { Answered: false };
        if (!await changed.IsCurrentAsync(video, ct).ConfigureAwait(false))
        {
            return SceneLeft.Unanswered;
        }

        var end = isGiven ? SceneLeft.Done : SceneLeft.Unanswered;
        foreach (var old in video.OldRemoteIds)
        {
            var left = await oldScenes.LeaveAsync(pass, video.VideoId, old, afterALibraryWalk, ct)
                .ConfigureAwait(false);
            pass.Tally.Add(new LinkRun { OldScenes = 1, OldScenesLeft = left is SceneLeft.Done ? 0 : 1 });
            end = LastOf(end, left);
            if (isGiven && left is SceneLeft.Done)
            {
                await changed.FinishAsync(video, old, pass.Target.Source, ct).ConfigureAwait(false);
            }
        }

        return end;
    }

    private static SceneLeft LastOf(SceneLeft one, SceneLeft other) => one > other ? one : other;
}
