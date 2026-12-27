using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>Builds one scene's folder for links.</summary>
/// <remarks>
/// In that folder Whisparr renames, replaces and deletes the link, and never the library's own file.
/// Everything done here goes into the tally of the pass.
/// </remarks>
internal sealed class SceneTreeLinking(
    FolderAddressPort addressing, LibrarySceneIdentityPort library, TreeReconcileStep folders)
{
    // Where one scene is to be registered: its own folder, or the root folder that reaches its library
    // folder where no folder of its own could be made. The folder comes before the registration, because
    // Whisparr reports a file for an entry whose folder is not there.
    //
    // onlyFile is the one library file to link, null for every file of the scene.
    internal async Task<SceneInTree> PlaceAsync(
        LinkPass pass, string folder, string remoteId, string? onlyFile, CancellationToken ct)
    {
        var inLibrary = await addressing.AddressAsync(pass.Whisparr.Instance, folder, ct).ConfigureAwait(false);
        var reached = inLibrary.InstancePath is { } onInstance
            ? ReachingRoot.From(onInstance, pass.InstanceRoots)
            : null;

        return await InTreeAsync(pass, folder, remoteId, onlyFile, reached, ct).ConfigureAwait(false)
            ?? new SceneInTree(new EntityPlacement(reached, null), null, inLibrary.Unanswered)
            {
                LibraryPathWithNoRootFolder = reached is null ? inLibrary.LibraryPath : null,
            };
    }

    // Null where the folder is in no library path, where no folder could be made, or where Whisparr has
    // no path for it. reached is taken from the library folder, because the folder for links is in none
    // of the root folders of a library path that has several.
    private async Task<SceneInTree?> InTreeAsync(
        LinkPass pass, string folder, string remoteId, string? onlyFile, string? reached, CancellationToken ct)
    {
        // The most specific one, because a link cannot leave the drive its file is on.
        if (PathText.MostSpecificRoot(folder, pass.Target.CoveRoots) is not { } coveRoot)
        {
            pass.Tally.Add(new LinkRun
            {
                AddressRefusals =
                [
                    new FolderAddressRefusal(
                        string.Empty, FolderAgreementRefusal.FolderUnderNoLibraryRoot, []),
                ],
            });
            return null;
        }

        var built = await folders.BuildAsync(
                coveRoot,
                remoteId,
                onlyFile is null
                    ? library.SceneFilePathsUnder(
                        remoteId, pass.Target.Source, coveRoot, pass.Target.CoveRoots, ct)
                    : OneFile(onlyFile),
                ct)
            .ConfigureAwait(false);
        pass.Tally.Add(new LinkRun
        {
            FoldersCreated = built.Created ? 1 : 0,
            LinksMade = built.Linked,
            LinksAlreadyThere = built.AlreadyThere,
            LinksOnAnotherDevice = built.OnAnotherDevice,
            LinksRefused = built.Refused,
            RootsWithNoTree = built.EntityFolder is null ? [coveRoot] : [],
        });

        if (built.EntityFolder is not { } entityFolder)
        {
            return null;
        }

        var addressed = await addressing.AddressAsync(pass.Whisparr.Instance, entityFolder, ct)
            .ConfigureAwait(false);
        if (addressed.InstancePath is not { } onInstance)
        {
            if (addressed.Refusal is { } refusal)
            {
                pass.Tally.Add(new LinkRun
                {
                    AddressRefusals = [new FolderAddressRefusal(addressed.CoveRoot, refusal, addressed.Tried)],
                });
            }

            return null;
        }

        return reached is null
            ? null
            : new SceneInTree(
                new EntityPlacement(reached, onInstance),
                new AddressedTree(
                    reached, entityFolder, onInstance, built.Linked + built.AlreadyThere > 0),
                Unread: false);
    }

    private static async IAsyncEnumerable<string> OneFile(string path)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield return path;
    }
}
