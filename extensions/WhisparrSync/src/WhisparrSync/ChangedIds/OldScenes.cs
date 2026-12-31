using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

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
/// Takes the files of a video from a scene that the video had before.
/// </summary>
/// <remarks>
/// Whisparr deletes the file it records for a scene when it replaces that file, and for a download this is
/// the library's own file. So the old scene must not go on recording it. Whisparr's own delete of a file is
/// never used, because it deletes that same file.
/// <para>
/// Whisparr downloads a monitored scene without a file. So the old scene is unmonitored first, except where
/// another video has it, and that video's file takes the place.
/// </para>
/// </remarks>
internal sealed class OldScenes(
    VideoFileGiving giving,
    EntityFiles files,
    OwnedScenePort library,
    SceneTreeLinking trees,
    OldSceneNames names,
    DownloadedScenePort downloads,
    TimeProvider clock)
{
    internal async Task<SceneLeft> LeaveAsync(
        LinkPass pass, int videoId, string old, bool afterALibraryWalk, CancellationToken ct)
    {
        int[] others = [.. (await library
            .ReadOwnersAsync(IdentityEndpoint.StandardFor(pass.Target.Source), [old], ct)
            .ConfigureAwait(false))[old]];
        if (others.Length > 0 && (await files.PathsOfAsync(others, ct).ConfigureAwait(false)).Count > 0)
        {
            // The walk leaves the scene as it is where it could not link the other file.
            if (afterALibraryWalk)
            {
                var read = await SceneReader.ReadHeldAsync([old], pass.Whisparr, ct).ConfigureAwait(false);
                return read?.GetValueOrDefault(old) is { HasFile: true, Path: { } at }
                    && OldSceneNames.IsFolderFor(old, at)
                        ? SceneLeft.Done
                        : SceneLeft.Unanswered;
            }

            var given = await GiveOneOfAsync(pass, others, old, ct).ConfigureAwait(false);
            if (!given.Answered)
            {
                return SceneLeft.Unanswered;
            }

            // Whisparr's record is in the folder for links now. A library sync removes the video's own link there
            // once Whisparr records the other file.
            if (given.Taken)
            {
                return SceneLeft.Done;
            }

            // Whisparr cannot use the other file. Monitored and without one, the scene would be downloaded.
        }

        return await UnmonitorAndTakeAsync(pass, videoId, old, ct).ConfigureAwait(false);
    }

    // Every video of the scene gets its files linked with the first one's.
    private async Task<GivenFiles> GiveOneOfAsync(
        LinkPass pass, IEnumerable<int> videos, string remoteId, CancellationToken ct)
    {
        foreach (var video in videos.Order())
        {
            if (await giving.GiveAsync(pass, video, remoteId, ct).ConfigureAwait(false) is { } given)
            {
                return given;
            }
        }

        return new GivenFiles(Answered: true, Taken: false);
    }

    private async Task<SceneLeft> UnmonitorAndTakeAsync(
        LinkPass pass, int videoId, string old, CancellationToken ct)
    {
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
        var end = Take(pass, old, await files.PathsOfAsync([videoId], ct).ConfigureAwait(false));
        return held switch
        {
            null => end,
            { InstanceId: { } entityId, Path: not null } => await MoveToTheLinksAsync(
                pass, videoId, old, entityId, held, end, ct).ConfigureAwait(false),
            _ => SceneLeft.Later,
        };
    }

    // Whisparr's record of a file follows the folder of its scene. In the one for links there is no such
    // file, so the record cannot name the library's file any more, and Whisparr drops it when it reads
    // the folder.
    private async Task<SceneLeft> MoveToTheLinksAsync(
        LinkPass pass,
        int videoId,
        string old,
        int entityId,
        WhisparrHeldCard held,
        SceneLeft end,
        CancellationToken ct)
    {
        var isInItsOwnFolder = held.Path is { } at && OldSceneNames.IsFolderFor(old, at);
        if (!isInItsOwnFolder && held.HasFile is false)
        {
            return end;
        }

        var (links, unplaced) = await FolderForLinksAsync(pass, videoId, old, ct).ConfigureAwait(false);
        if (!isInItsOwnFolder)
        {
            var moved = links is null
                ? unplaced
                : await MoveAsync(pass, entityId, links.RootFolderPath, links.OnInstance, ct).ConfigureAwait(false);
            if (moved is not SceneLeft.Done)
            {
                return moved;
            }
        }
        else if (held.HasFile is not false && !pass.Whisparr.Counted(
            await pass.Whisparr.Instance.RescanSceneAsync(entityId, ct).ConfigureAwait(false)).Taken)
        {
            return SceneLeft.Unanswered;
        }

        // An accepted command is not a finished one, so only what Whisparr records counts. A file that is only
        // Whisparr's stays recorded, because it is in the folder.
        if (pass.Whisparr.Counted(
                await pass.Whisparr.Instance.ReadRecordedFilesAsync(entityId, ct).ConfigureAwait(false))
            .Value is not { } recorded
            || !recorded.All(name => names.IsThere(old, name)))
        {
            return SceneLeft.Unanswered;
        }

        return end is SceneLeft.Done && links is not null && recorded.Count == 0
            ? await PutInARootFolderAsync(pass, entityId, links, ct).ConfigureAwait(false)
            : end;
    }

    // Whisparr chooses the folder anew when it imports a file for a scene that has none. It takes the root
    // folder that the scene is in, and imports nothing where there is none. The folder for links is outside
    // the root folder where that is a folder below the library path.
    private static async Task<SceneLeft> PutInARootFolderAsync(
        LinkPass pass, int entityId, AddressedTree links, CancellationToken ct)
        => PathText.MostSpecificRoot(links.OnInstance, [.. pass.InstanceRoots.Select(root => root.Path)])
            is not null
            ? SceneLeft.Done
            : await MoveAsync(pass, entityId, links.RootFolderPath, folder: null, ct).ConfigureAwait(false);

    private async Task<(AddressedTree? Links, SceneLeft Unplaced)> FolderForLinksAsync(
        LinkPass pass, int videoId, string old, CancellationToken ct)
    {
        if (await files.FolderOfAsync(videoId, ct).ConfigureAwait(false) is not { } folder)
        {
            return (null, SceneLeft.Later);
        }

        var placing = pass with { Tally = new LinkTally() };
        var placed = await trees.PlaceAsync(placing, folder, old, onlyFile: null, ct).ConfigureAwait(false);
        pass.Tally.Add(placing.Tally.Total with { FoldersCreated = 0 });
        if (placed.Addressed is null && placed.LibraryPathWithNoRootFolder is { } libraryPath)
        {
            pass.Tally.Add(new LinkRun { LibraryPathsWithNoRootFolder = [libraryPath] });
        }

        return (placed.Addressed, placed.Unread ? SceneLeft.Unanswered : SceneLeft.Later);
    }

    private static async Task<SceneLeft> MoveAsync(
        LinkPass pass, int entityId, string rootFolder, string? folder, CancellationToken ct)
    {
        var moved = pass.Whisparr.Counted(
            await pass.Whisparr.Instance.MoveSceneFolderAsync(entityId, rootFolder, folder, ct)
                .ConfigureAwait(false));
        if (moved.Taken)
        {
            return SceneLeft.Done;
        }

        return moved.NotAnswered ? SceneLeft.Unanswered : SceneLeft.Later;
    }

    private SceneLeft Take(LinkPass pass, string old, IReadOnlyList<string> ofTheVideo)
    {
        var (removed, stillThere, allRead) = names.Remove(old, ofTheVideo);
        pass.Tally.Add(new LinkRun { LinksRemoved = removed, LinksWaiting = stillThere });
        return stillThere > 0 || !allRead ? SceneLeft.Later : SceneLeft.Done;
    }
}
