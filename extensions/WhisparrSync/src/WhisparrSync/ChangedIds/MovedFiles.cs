using WhisparrSync.Contracts;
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
    /// <summary>The videos whose ID changed, each with the ID that it has now.</summary>
    internal async Task<IReadOnlySet<(int VideoId, string RemoteId)>> ReadChangedAsync(
        MetadataSource source, CancellationToken ct)
        => await changed.ReadAsync(source, videoId: null, ct)
            .Select(video => (video.VideoId, video.RemoteId))
            .ToHashSetAsync(cancellationToken: ct)
            .ConfigureAwait(false);

    /// <param name="target">Where the files are moved.</param>
    /// <param name="offeredByAWalk">What <see cref="ReadChangedAsync"/> answered before a walk that has just
    /// given every scene its files. Whisparr can still be importing them, and would import a file given twice
    /// a second time. The walk did not offer the new scene of a video that changed after that, so such a
    /// video is left to a job. Null where there was no walk.</param>
    /// <param name="ct">Stops the run.</param>
    internal async Task<LinkRun> MoveAsync(
        LinkTarget target, IReadOnlySet<(int VideoId, string RemoteId)>? offeredByAWalk, CancellationToken ct)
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
                        if (offeredByAWalk?.Contains((video.VideoId, video.RemoteId)) is false)
                        {
                            end = SceneLeft.Unanswered;
                            continue;
                        }

                        end = LastOf(end, await MoveAsync(
                            pass, video, afterALibraryWalk: offeredByAWalk is not null, ct).ConfigureAwait(false));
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
