using WhisparrSync.Contracts;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>
/// Links the files of one scene and gives them to its entry in Whisparr. A scene Whisparr does not
/// have is never added, so a scope that left it out stays in force. The files go to the entry by
/// Whisparr's own number for it, never by what Whisparr reads out of a file name.
/// </summary>
internal sealed class SceneHandOver(SceneTreeLinking scenes, TreeSweepStep sweep)
{
    // Answers null where Whisparr's answers settled the scene, a refusal included. Otherwise it
    // names what a later try may get past: the library path where the missing answer was about that
    // path, which every scene in it shares, and else the scene's ID.
    //
    // onlyFile is the one library file to link and import, null for every file of the scene.
    internal async Task<string?> HandOverAsync(
        LinkPass pass, string folder, string remoteId, string? onlyFile, CancellationToken ct)
    {
        var target = pass.Whisparr;
        if (target.Counted(await target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct).ConfigureAwait(false))
            .Value is not { } held)
        {
            pass.Tally.Add(new LinkRun { ScenesNotConfirmed = 1 });
            return remoteId;
        }

        if (held.State is WhisparrEntityState.NotAdded)
        {
            pass.Tally.Add(new LinkRun { ScenesWithoutAnEntry = 1 });
            return null;
        }

        if (held.InstanceId is not { } entityId)
        {
            pass.Tally.Add(new LinkRun { ScenesNotConfirmed = 1 });
            return null;
        }

        var placed = await scenes.PlaceAsync(pass, folder, remoteId, onlyFile, ct).ConfigureAwait(false);
        if (placed.Addressed is not { } addressed)
        {
            if (placed.LibraryPathWithNoRootFolder is { } libraryPath)
            {
                pass.Tally.Add(new LinkRun { LibraryPathsWithNoRootFolder = [libraryPath] });
            }

            return placed.Unread ? PathText.MostSpecificRoot(folder, pass.Target.CoveRoots) : null;
        }

        // Whisparr deletes its record of a file when the folder it is told to use holds none, so an
        // entry is not moved to a folder with no link in it.
        if (!addressed.HoldsALink)
        {
            return null;
        }

        // Files given to an entry recorded elsewhere would be copied, so none follow a move that
        // did not happen.
        var relocated = await HeldSceneMover.MoveAsync(target, held, addressed, ct).ConfigureAwait(false);
        if (relocated.Act is not (RelocationAct.AlreadyThere or RelocationAct.Moved))
        {
            pass.Tally.Add(NotMoved(relocated));
            return relocated.Answer is { NotAnswered: true } ? remoteId : null;
        }

        var (removed, stillThere, unread) =
            sweep.SweepLeftBehind(remoteId, addressed.EntityFolder, pass.Target.CoveRoots);
        pass.Tally.Add(new LinkRun { LinksRemoved = removed, LinksWaiting = stillThere + unread });

        // Read before the move, so it names a file in this folder only where nothing moved.
        var heldFile = relocated.Act is RelocationAct.AlreadyThere ? held.FileName : null;
        var imported = await FolderImport
            .SceneFolderAsync(pass, addressed, entityId, heldFile, onlyFile, countsRecorded: true, ct)
            .ConfigureAwait(false);
        return imported.Unanswered ? remoteId : null;
    }

    private static LinkRun NotMoved(TreeRelocation relocated)
        => relocated.Refused ? new LinkRun { ScenesRefused = 1 } : new LinkRun { ScenesNotConfirmed = 1 };
}
