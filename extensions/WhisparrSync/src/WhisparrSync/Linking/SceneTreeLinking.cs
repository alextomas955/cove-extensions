using WhisparrSync.Addressing;
using WhisparrSync.ChangedIds;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>
/// Builds one scene's folder for links. There Whisparr renames, replaces and deletes the link, and
/// never the library's own file.
/// </summary>
internal sealed class SceneTreeLinking(
    FolderAddressPort addressing,
    LibrarySceneIdentityPort library,
    TreeReconcileStep folders,
    LinkedScenePort linked)
{
    // Where one scene is to be registered: its own folder, or the root folder that reaches its
    // library folder where no folder of its own could be made. The folder comes before the
    // registration, because Whisparr reports a file for an entry whose folder is not there.
    //
    // onlyFile is the one library file to link, null for every file of the scene.
    internal async Task<SceneInTree> PlaceAsync(
        LinkPass pass, string folder, string remoteId, string? onlyFile, CancellationToken ct)
    {
        var inLibrary = await addressing.AddressAsync(pass.Whisparr.Instance, folder, ct).ConfigureAwait(false);
        var reached = inLibrary.InstancePath is { } onInstance
            ? ReachingRoot.From(onInstance, pass.InstanceRoots)
            : null;

        if (reached is null
            && onlyFile is null
            && !inLibrary.Unanswered
            && await ReachedCopyAsync(pass, folder, remoteId, ct).ConfigureAwait(false) is { } copy)
        {
            (folder, reached) = copy;
        }

        var (links, addressed) = await InTreeAsync(pass, folder, remoteId, onlyFile, reached, ct)
            .ConfigureAwait(false);
        if (addressed is not null)
        {
            return new SceneInTree(
                new EntityPlacement(addressed.RootFolderPath, addressed.OnInstance), addressed, Unread: false)
            {
                Links = links,
            };
        }

        return new SceneInTree(new EntityPlacement(reached, null), null, inLibrary.Unanswered)
        {
            Links = links,
            LibraryPathWithNoRootFolder = reached is null ? inLibrary.LibraryPath : null,
        };
    }

    // A scene can have files in several library paths, and the folder it came with can be in one that
    // Whisparr cannot use.
    private async Task<(string Folder, string Reached)?> ReachedCopyAsync(
        LinkPass pass, string folder, string remoteId, CancellationToken ct)
    {
        var tried = PathText.MostSpecificRoot(folder, pass.Target.CoveRoots);
        foreach (var coveRoot in pass.Target.CoveRoots.Where(root => root != tried))
        {
            // Known for each library path after the first scene, so the database is not asked about a path
            // that Whisparr does not see.
            var agreed = await addressing.AgreedRootAsync(pass.Whisparr.Instance, coveRoot, ct)
                .ConfigureAwait(false);
            if (agreed.InstancePath is null)
            {
                continue;
            }

            // A library path can hold another one, whose files are not reached through this path.
            var file = await library
                .SceneFilesUnder(remoteId, pass.Target.Source, coveRoot, pass.Target.CoveRoots, ct)
                .FirstOrDefaultAsync(
                    one => PathText.MostSpecificRoot(one.Path, pass.Target.CoveRoots) == coveRoot, ct)
                .ConfigureAwait(false);
            if (file is null || PathText.FolderOf(file.Path) is not { } other)
            {
                continue;
            }

            var addressed = await addressing.AddressAsync(pass.Whisparr.Instance, other, ct)
                .ConfigureAwait(false);
            if (addressed.InstancePath is { } onInstance
                && ReachingRoot.From(onInstance, pass.InstanceRoots) is { } reached)
            {
                return (other, reached);
            }
        }

        return null;
    }

    // Links is null where the folder is in no library path or where no folder could be made, and Addressed
    // also where Whisparr has no path for it. reached is taken from the library folder, because the folder
    // for links is in none of the root folders of a library path that has several.
    private async Task<(LinkedFolder? Links, AddressedTree? Addressed)> InTreeAsync(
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
            return (null, null);
        }

        var videoIds = new HashSet<int>();
        var ofTheScene = PathsOf(
            library.SceneFilesUnder(remoteId, pass.Target.Source, coveRoot, pass.Target.CoveRoots, ct), videoIds);
        var built = await folders.BuildAsync(
                coveRoot,
                remoteId,
                onlyFile is null ? ofTheScene : OneFile(onlyFile),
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
            return (null, null);
        }

        var links = LinkedFolder.Compare(
            entityFolder,
            built.NamesBefore,
            onlyFile is null
                ? built.Library
                : await WithTheOthersAsync(built.Library, ofTheScene, ct).ConfigureAwait(false));

        // After the files of the scene were read above, which gives its videos.
        if (built.Linked + built.AlreadyThere > 0)
        {
            await linked.RecordAsync(remoteId, pass.Target.Source, videoIds, ct).ConfigureAwait(false);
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

            return (links, null);
        }

        return (links, reached is null
            ? null
            : new AddressedTree(reached, onInstance, built.Linked + built.AlreadyThere > 0, links));
    }

    private static async Task<SceneFilesRead> WithTheOthersAsync(
        SceneFilesRead linked, IAsyncEnumerable<string> ofTheScene, CancellationToken ct)
    {
        var files = new HashSet<FileIdentity>(linked.Files);
        var allRead = linked.All;
        await foreach (var path in ofTheScene.WithCancellation(ct).ConfigureAwait(false))
        {
            if (TreeLinkPort.Identify(path) is { } file)
            {
                files.Add(file.Identity);
            }
            else
            {
                allRead = false;
            }
        }

        return new SceneFilesRead(files, allRead);
    }

    private static async IAsyncEnumerable<string> PathsOf(
        IAsyncEnumerable<LibrarySceneFile> files, HashSet<int> videoIds)
    {
        await foreach (var file in files.ConfigureAwait(false))
        {
            videoIds.Add(file.VideoId);
            yield return file.Path;
        }
    }

    private static async IAsyncEnumerable<string> OneFile(string path)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield return path;
    }
}
