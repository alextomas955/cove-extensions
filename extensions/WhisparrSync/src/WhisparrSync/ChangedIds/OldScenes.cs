using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Linking;
using WhisparrSync.Scene;

namespace WhisparrSync.ChangedIds;

// Of several scenes, the last of these values decides when the next run starts.
internal enum SceneLeft
{
    Done,

    /// <summary>For the next scan or library sync, because asking again soon would change nothing.</summary>
    Later,

    /// <summary>Whisparr did not answer, or has not done yet what it was asked.</summary>
    Unanswered,
}

/// <summary>
/// Takes the file of a video from a scene that the video had before.
/// </summary>
/// <remarks>
/// Whisparr deletes the file it records for a scene when it replaces that file, and it is the library's own
/// file. So the old scene must not go on recording it.
/// <para>
/// Whisparr downloads a monitored scene without a file. So the old scene is unmonitored first, except where
/// another video has it, and that video's file takes the place.
/// </para>
/// </remarks>
internal sealed class OldScenes(
    ScenePlaces places, SceneGiving giving, DownloadedScenePort downloads, TimeProvider clock)
{
    internal async Task<SceneLeft> LeaveAsync(LinkPass pass, string old, CancellationToken ct)
    {
        // Another video can have this scene now, for example where two videos changed IDs with each other. The
        // scene gets its file at once and stays monitored. The old scene of that video has the file too until
        // that video has its turn.
        var place = await places.FindAlsoOfOldScenesAsync(pass, old, ct).ConfigureAwait(false);
        if (place.Unread is not null)
        {
            return SceneLeft.Unanswered;
        }

        if (place.Files.Count > 0
            && await GiveAnotherAsync(pass, old, place.Files, ct).ConfigureAwait(false) is { } given)
        {
            return given;
        }

        // Whisparr cannot use another file. Monitored and without one, the scene would be downloaded.
        var (told, held) = await new SceneVerbTarget(pass.Whisparr, old).UnmonitorAsync(ct).ConfigureAwait(false);
        if (told.Kind is RefusalKind.None)
        {
            pass.Tally.Add(new LinkRun { OldScenesUnmonitored = 1 });
        }
        else if (told.Kind is not RefusalKind.SceneIsAlreadyInThatState)
        {
            return told.Kind is RefusalKind.DidNotReachWhisparr ? SceneLeft.Unanswered : SceneLeft.Later;
        }

        // The backstop can read the import of the old scene again. It would note that scene for the video anew,
        // and one that the user monitors by then would be unmonitored again.
        await downloads.NoteDeletedAsync(old, clock.GetUtcNow(), keepsEarlier: false, ct).ConfigureAwait(false);
        return held switch
        {
            null => SceneLeft.Done,
            { InstanceId: { } entityId, Path: { } path } => await FileRelease.ReleaseAsync(
                pass, entityId, path, held.HasFile, ct).ConfigureAwait(false),
            _ => SceneLeft.Later,
        };
    }

    // Null where Whisparr can use none of the files.
    private async Task<SceneLeft?> GiveAnotherAsync(
        LinkPass pass, string old, IReadOnlyList<PlacedFile> files, CancellationToken ct)
    {
        var target = pass.Whisparr;
        if (await new SceneVerbTarget(target, old).ReadRowAsync(ct).ConfigureAwait(false) is not { } held)
        {
            return SceneLeft.Unanswered;
        }

        if (held is not { InstanceId: { } entityId, Path: { } path })
        {
            return null;
        }

        // Both files can be in one folder, and Whisparr would then record them both.
        var dropped = await FileRelease.ReleaseAsync(pass, entityId, path, held.HasFile, ct).ConfigureAwait(false);
        if (dropped is not SceneLeft.Done)
        {
            return dropped;
        }

        var given = await giving
            .GiveAsync(pass, old, new GivenTo(entityId, Folder: null, FileName: null, MayHaveAFile: false), files, ct)
            .ConfigureAwait(false);
        pass.Tally.Add(given.Counted);
        if (given.IsTaken)
        {
            return SceneLeft.Done;
        }

        return given.Answer is { NotAnswered: true } ? SceneLeft.Unanswered : null;
    }
}
