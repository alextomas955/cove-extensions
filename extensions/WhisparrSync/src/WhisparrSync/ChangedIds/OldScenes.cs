using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Linking;
using WhisparrSync.Paths;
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
/// file. So the old scene must not go on recording it. Whisparr's own delete of a file is never used, because
/// it deletes that same file.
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
        var place = await places.FindAsync(pass, old, ct).ConfigureAwait(false);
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
            { InstanceId: { } entityId, Path: { } path } => await DropFileAsync(
                pass, old, entityId, path, held.HasFile, ct).ConfigureAwait(false),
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
        var dropped = await DropFileAsync(pass, old, entityId, path, held.HasFile, ct).ConfigureAwait(false);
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

    // Whisparr's record of a file follows the folder of its scene. Where that folder is not there, Whisparr
    // drops the record when it reads the folder, and leaves the file alone.
    //
    // The folder is in a root folder, because Whisparr chooses the one for a later download in the root folder
    // that the scene is in.
    private static async Task<SceneLeft> DropFileAsync(
        LinkPass pass, string old, int entityId, string path, bool? hasFile, CancellationToken ct)
    {
        string[] roots = [.. pass.InstanceRoots.Select(root => root.Path)];
        if ((PathText.MostSpecificRoot(path, roots) ?? roots.FirstOrDefault()) is not { } root
            || PathText.CandidateUnder(root, old) is not { } empty)
        {
            return SceneLeft.Later;
        }

        if (hasFile is false && PathText.IsSame(path, empty))
        {
            return SceneLeft.Done;
        }

        var target = pass.Whisparr;
        var moved = target.Counted(
            await target.Instance.MoveSceneFolderAsync(entityId, root, empty, ct).ConfigureAwait(false));
        if (!moved.Taken)
        {
            return moved.NotAnswered ? SceneLeft.Unanswered : SceneLeft.Later;
        }

        // An accepted command is not a finished one, so only what Whisparr records counts.
        return hasFile is false
            || target.Counted(await target.Instance.ReadRecordedFilesAsync(entityId, ct).ConfigureAwait(false))
                .Value is { Count: 0 }
                ? SceneLeft.Done
                : SceneLeft.Unanswered;
    }
}
