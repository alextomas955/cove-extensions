using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Paths;
using WhisparrSync.Scene;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// Gives Whisparr the file of each changed video for the scene that the video has, and has an old scene give it
/// up.
/// </summary>
internal sealed class MovedScenes(
    ChangedIdPort changed,
    ScenePlaces places,
    SceneHandOver scenes,
    ScenesMovedTogether together,
    OldScenes oldScenes)
{
    internal async Task<SceneLeft> MoveEachAsync(LinkPass pass, CancellationToken ct)
    {
        var end = SceneLeft.Done;
        var areMoved = false;
        await foreach (var video in changed.ReadAsync(pass.Target.Source, videoId: null, ct).ConfigureAwait(false))
        {
            pass.Whisparr.Unanswered.ThrowIfStopped();
            areMoved = areMoved || await together
                .RunWhereManyAsync(pass, AsyncEnumerable.Empty<string>, ct).ConfigureAwait(false);
            end = LastOf(end, await MoveAsync(pass with { MovedVideo = video.VideoId }, video, ct)
                .ConfigureAwait(false));
        }

        return end;
    }

    /// <summary>Null where nothing changed for the video.</summary>
    internal async Task<SceneLeft?> MoveOneAsync(LinkPass pass, int videoId, CancellationToken ct)
        => await changed.ReadAsync(pass.Target.Source, videoId, ct).FirstOrDefaultAsync(ct).ConfigureAwait(false)
            is { } video
                ? await MoveAsync(pass with { MovedVideo = videoId }, video, ct).ConfigureAwait(false)
                : null;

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

        // The file was looked for under this ID, and the ID can be changed during that. The next run then takes
        // the file from this scene.
        if (isRefused && !await changed.IsCurrentAsync(video, ct).ConfigureAwait(false))
        {
            return SceneLeft.Unanswered;
        }

        if (isRefused
            && await UnmonitorAsync(
                    pass,
                    new SceneVerbTarget(pass.Whisparr, video.RemoteId),
                    new LinkRun { ScenesOutOfReach = 1 },
                    ct).ConfigureAwait(false) is var unmonitored
            and not SceneLeft.Done)
        {
            return unmonitored;
        }

        var isCurrent = await changed.IsCurrentAsync(video, ct).ConfigureAwait(false);

        // Where the ID was changed again after Whisparr got the file, the next run takes it from this scene.
        if (handed.Unread is not null || !(isCurrent || handed.Taken))
        {
            return SceneLeft.Unanswered;
        }

        // The next run finds out how an import ended.
        await (handed.Imports ? changed.LeaveOldScenesAsync(video, ct) : changed.FinishAsync(video, ct))
            .ConfigureAwait(false);
        return (isCurrent, handed.Imports) switch
        {
            (false, _) => SceneLeft.Unanswered,
            (_, true) => SceneLeft.Later,
            _ => SceneLeft.Done,
        };
    }

    // Whisparr had the file, and cannot use it where it is now. Whisparr downloads a monitored scene or movie
    // without a file, and the user has this one.
    internal static async Task<SceneLeft> UnmonitorAsync(
        LinkPass pass, SceneVerbTarget item, LinkRun counted, CancellationToken ct)
    {
        var (told, held) = await item.UnmonitorAsync(ct).ConfigureAwait(false);
        if (told.Kind is RefusalKind.None)
        {
            pass.Tally.Add(counted);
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

    internal static bool IsOnDisk(string path) => FilePathPort.IsThere(path) is true;

    private static SceneLeft LastOf(SceneLeft one, SceneLeft other) => one > other ? one : other;
}
