using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// One scene's folder as it was just read. <c>Removable</c> counts the links whose file has no name
/// left in the library.
/// </summary>
/// <remarks>
/// <c>RemoteId</c> is null where the folder's name does not say which scene it is for.
/// </remarks>
internal sealed record SweptFolder(
    string TreeRoot,
    string Path,
    string? RemoteId,
    int Removable,
    int WaitingToSettle,
    int NotComposedHere);

/// <summary>
/// Takes back the links whose library files are gone, or are linked elsewhere now. A pass of its
/// own over the folders on disk, because the library no longer names a scene whose last file was
/// deleted.
/// </summary>
/// <remarks>
/// The last link of a scene whose video Cove still has is removed only where Whisparr already
/// records the scene at another folder that holds its link. Without its file, a monitored scene is
/// downloaded again. A link with no other name does not show that the file is gone: the file can have
/// moved to another drive a moment ago, and some network shares report one name for every file.
/// </remarks>
internal sealed class TreeSweepStep(TimeProvider clock, LibraryRoots roots, FileRefusalLog refusals)
{
    /// <summary>
    /// Every folder in the trees of every library path, streamed. Whisparr imports into folders of
    /// its own naming here too, and the guard keeps every name in those.
    /// </summary>
    internal IEnumerable<SweptFolder> Folders(CancellationToken ct)
    {
        foreach (var coveRoot in roots.Read())
        {
            if (TreePathGuard.TreeRootUnder(coveRoot) is not { } treeRoot)
            {
                continue;
            }

            foreach (var folder in TreeLinkPort.FoldersIn(treeRoot))
            {
                ct.ThrowIfCancellationRequested();
                if (PathText.CandidateUnder(treeRoot, folder) is { } path)
                {
                    yield return Read(treeRoot, path, TreePathGuard.RemoteIdIn(folder));
                }
            }
        }
    }

    /// <summary>
    /// Decides about each name again, because time has passed since <paramref name="folder"/> was
    /// read. Answers how many links went, and how many the file system did not let go.
    /// </summary>
    /// <returns>Null where nothing was removed, because <paramref name="keepsTheLast"/> is true and
    /// no link in the folder has another name.</returns>
    internal (int Removed, int StillThere)? RemoveLinksIn(SweptFolder folder, bool keepsTheLast)
    {
        var names = NamesIn(folder.Path).ToList();
        if (keepsTheLast && !names.Any(name => name.Kept is TreeNameKept.StillNamedElsewhere))
        {
            return null;
        }

        var removed = 0;
        var stillThere = 0;
        foreach (var (path, _) in names.Where(name => name.Kept is null))
        {
            if (TreeLinkPort.Remove(folder.TreeRoot, path, refusals))
            {
                removed++;
            }
            else if (File.Exists(path))
            {
                stillThere++;
            }
        }

        return (removed, stillThere);
    }

    /// <summary>
    /// Takes back the links of one scene that are left in its folder under another library path, and
    /// answers how many.
    /// </summary>
    /// <remarks>
    /// A file that moved on its drive has a link in <paramref name="entityFolder"/> too, and the sweep
    /// keeps each of two links for the other. One that moved to another drive left a link that is its
    /// only name. Only for a scene that Whisparr records at <paramref name="entityFolder"/>: until it
    /// does, its record of a file can name the old link.
    /// </remarks>
    internal int SweepLeftBehind(string remoteId, string entityFolder, IReadOnlyList<string> coveRoots)
    {
        var removed = 0;
        HashSet<FileIdentity>? linkedNow = null;
        foreach (var coveRoot in coveRoots)
        {
            if (TreePathGuard.TreeRootUnder(coveRoot) is not { } treeRoot
                || TreePathGuard.EntityFolderIn(treeRoot, remoteId) is not { } oldFolder
                || string.Equals(oldFolder, entityFolder, StringComparison.OrdinalIgnoreCase)
                || !AreTwoFolders(oldFolder, entityFolder))
            {
                continue;
            }

            foreach (var name in TreeLinkPort.NamesIn(oldFolder))
            {
                if (PathText.CandidateUnder(oldFolder, name) is not { } namePath)
                {
                    continue;
                }

                var file = TreeLinkPort.Identify(namePath);
                if ((TreeLinkRemovalGuard.Decide(oldFolder, namePath, file, clock.GetUtcNow()) is null
                        || TreeLinkRemovalGuard.IsLeftBehind(
                            oldFolder, namePath, file, linkedNow ??= LinkedIn(entityFolder)))
                    && TreeLinkPort.Remove(treeRoot, namePath, refusals))
                {
                    removed++;
                }
            }
        }

        return removed;
    }

    // Cove can have one folder under two library paths. The links in it are then the ones in use.
    private static bool AreTwoFolders(string oldFolder, string entityFolder)
        => TreeLinkPort.IdentifyFolder(oldFolder) is { } old
            && TreeLinkPort.IdentifyFolder(entityFolder) is { } current
            && old != current;

    private static HashSet<FileIdentity> LinkedIn(string entityFolder)
        => [.. TreeLinkPort.NamesIn(entityFolder)
            .Select(name => PathText.CandidateUnder(entityFolder, name) is { } path
                && TreeLinkPort.Identify(path) is { } file
                && TreePathGuard.IsComposedName(name, file.Identity)
                    ? file.Identity
                    : (FileIdentity?)null)
            .OfType<FileIdentity>()];

    private SweptFolder Read(string treeRoot, string path, string? remoteId)
    {
        var removable = 0;
        var waitingToSettle = 0;
        var notComposedHere = 0;
        foreach (var (_, kept) in NamesIn(path))
        {
            switch (kept)
            {
                case null:
                    removable++;
                    break;
                case TreeNameKept.NotComposedHere:
                    notComposedHere++;
                    break;
                case TreeNameKept.WaitingToSettle:
                    waitingToSettle++;
                    break;
                case TreeNameKept.StillNamedElsewhere:
                case TreeNameKept.OutsideTheEntityFolder:
                case TreeNameKept.IdentityCouldNotBeRead:
                    break;
                default:
                    throw new UnreachableException();
            }
        }

        return new SweptFolder(treeRoot, path, remoteId, removable, waitingToSettle, notComposedHere);
    }

    private IEnumerable<(string Path, TreeNameKept? Kept)> NamesIn(string folder)
    {
        var now = clock.GetUtcNow();
        foreach (var name in TreeLinkPort.NamesIn(folder))
        {
            if (PathText.CandidateUnder(folder, name) is { } path)
            {
                yield return (path, TreeLinkRemovalGuard.Decide(folder, path, TreeLinkPort.Identify(path), now));
            }
        }
    }
}
