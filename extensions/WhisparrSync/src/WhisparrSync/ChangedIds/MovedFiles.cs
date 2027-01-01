using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Paths;
using WhisparrSync.Scene;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// Tells Whisparr of each video whose ID changed or whose file has another place or name now. Whisparr gets
/// the file for the scene that the video has, and an old scene gives it up.
/// </summary>
internal sealed class MovedFiles(
    ChangedIdPort changed,
    ScenePlaces places,
    SceneHandOver scenes,
    OldScenes oldScenes,
    LinkAiming aiming,
    ChangedIdsState state,
    InstanceCatalogueCache cache)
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
                    await foreach (var video in changed.ReadAsync(target.Source, videoId: null, ct)
                        .ConfigureAwait(false))
                    {
                        pass.Whisparr.Unanswered.ThrowIfStopped();
                        end = LastOf(end, await MoveAsync(pass with { MovedVideo = video.VideoId }, video, ct)
                            .ConfigureAwait(false));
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

    // The old scenes first. Whisparr would record the file for both, and the old scene would take it along when
    // its file is replaced or deleted. What was noted of them goes last, because it is what a later run starts
    // from.
    private async Task<SceneLeft> MoveAsync(LinkPass pass, ChangedId video, CancellationToken ct)
    {
        // The user can change the ID again at any time, also before this video has its turn.
        if (!await changed.IsCurrentAsync(video, ct).ConfigureAwait(false))
        {
            return SceneLeft.Unanswered;
        }

        string[] moved = [.. video.MovedPaths.Where(IsOnDisk)];

        // The drive of the file can be away, or Renamer can have just given it another name.
        var place = await places.FindAsync(pass, video.RemoteId, ct).ConfigureAwait(false);
        if (place is { Files.Count: 0, Why.FilesNotOnDisk: > 0 })
        {
            pass.Tally.Add(place.Why.Plus(
                new LinkRun { OldScenes = video.OldRemoteIds.Count, OldScenesLeft = video.OldRemoteIds.Count }));
            return SceneLeft.Later;
        }

        var end = SceneLeft.Done;
        foreach (var old in video.OldRemoteIds)
        {
            var left = await oldScenes.LeaveAsync(pass, old, ct).ConfigureAwait(false);
            pass.Tally.Add(new LinkRun { OldScenes = 1, OldScenesLeft = left is SceneLeft.Done ? 0 : 1 });
            end = LastOf(end, left);
        }

        if (end is not SceneLeft.Done)
        {
            return end;
        }

        return place.Why.FilesOfOldScenes > 0
            ? await WaitAsync(pass, video, place.Why, ct).ConfigureAwait(false)
            : await GiveAsync(pass, video, [.. moved, .. place.Files.Select(file => file.LibraryPath)], ct)
                .ConfigureAwait(false);
    }

    // The newest file is of another video whose old scene still has it. The scene gets that one later, or the
    // file of this video if the other one is changed again or deleted. In the run that takes the file from the
    // old scenes, the other video can still have its turn, so only a later run says that this one waits.
    private async Task<SceneLeft> WaitAsync(LinkPass pass, ChangedId video, LinkRun why, CancellationToken ct)
    {
        if (!await changed.IsCurrentAsync(video, ct).ConfigureAwait(false))
        {
            return SceneLeft.Unanswered;
        }

        if (video.OldRemoteIds.Count == 0)
        {
            pass.Tally.Add(why);
        }

        await changed.LeaveOldScenesAsync(video, ct).ConfigureAwait(false);
        return SceneLeft.Later;
    }

    private async Task<SceneLeft> GiveAsync(
        LinkPass pass, ChangedId video, string[] onDisk, CancellationToken ct)
    {
        var handed = await scenes.HandOverAsync(pass, video.RemoteId, ct).ConfigureAwait(false);
        var isRefused = video.MovedPaths.Count > 0 && handed is { Taken: false, Unread: null };

        // Renamer can move a file of the scene during this run, and a later run then finds it.
        if (isRefused && !onDisk.All(IsOnDisk))
        {
            return SceneLeft.Later;
        }

        if (isRefused
            && await UnmonitorAsync(pass, video.RemoteId, ct).ConfigureAwait(false) is var unmonitored
            and not SceneLeft.Done)
        {
            return unmonitored;
        }

        var isCurrent = await changed.IsCurrentAsync(video, ct).ConfigureAwait(false);

        // Where the ID was changed again after Whisparr got the file, the next run takes it from this scene.
        if (handed.Unread is null && (isCurrent || handed.Taken))
        {
            await changed.FinishAsync(video, ct).ConfigureAwait(false);
            return isCurrent ? SceneLeft.Done : SceneLeft.Unanswered;
        }

        return SceneLeft.Unanswered;
    }

    // Whisparr had the file, and cannot use it where it is now. Whisparr downloads a monitored scene without a
    // file, and the user has this one.
    private static async Task<SceneLeft> UnmonitorAsync(LinkPass pass, string remoteId, CancellationToken ct)
    {
        var (told, held) = await new SceneVerbTarget(pass.Whisparr, remoteId).UnmonitorAsync(ct).ConfigureAwait(false);
        if (told.Kind is RefusalKind.None)
        {
            pass.Tally.Add(new LinkRun { ScenesOutOfReach = 1 });
        }

        if (told.Kind is RefusalKind.None or RefusalKind.SceneIsAlreadyInThatState)
        {
            // Whisparr goes on naming the file until it reads the folder again, and another video can take that name.
            if (held?.InstanceId is { } entityId)
            {
                _ = pass.Whisparr.Counted(
                    await pass.Whisparr.Instance.RescanSceneAsync(entityId, ct).ConfigureAwait(false));
            }

            return SceneLeft.Done;
        }

        return told.Kind is RefusalKind.DidNotReachWhisparr ? SceneLeft.Unanswered : SceneLeft.Later;
    }

    private static bool IsOnDisk(string path) => FilePathPort.IsThere(path) is true;

    private static SceneLeft LastOf(SceneLeft one, SceneLeft other) => one > other ? one : other;
}
