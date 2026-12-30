using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// One scene's folder as it was just read. <c>Removable</c> counts the links that are the only name of
/// their file. <c>RemovableOnceDeleted</c> counts the links whose file has more names, all of them links of
/// this scene. <c>NamedElsewhere</c> counts the links whose file has a name that is not one. <c>Waiting</c> counts the links that a later reading can decide about: the file changed too
/// recently, or could not be read.
/// </summary>
/// <remarks>
/// <c>RemoteId</c> is null where the folder's name does not say which scene it is for.
/// </remarks>
internal sealed record SweptFolder(
    string TreeRoot,
    string Path,
    string? RemoteId,
    int Removable,
    int RemovableOnceDeleted,
    int NamedElsewhere,
    int Waiting,
    int NotComposedHere)
{
    // Whether a link would stay beside the ones that go from the folder of a scene that Cove has.
    internal bool KeepsALink => RemovableOnceDeleted + NamedElsewhere > 0;
}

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
    /// <param name="recorded">The files that Whisparr records for the scene. Null where it is not to
    /// decide.</param>
    /// <returns>Null where nothing was removed, because <paramref name="isOwned"/> is true and no file that
    /// stays is one Whisparr can use. That is a file in <paramref name="recorded"/>, a download that Whisparr
    /// named itself included. Without <paramref name="recorded"/> it is a link whose file has another name.
    /// </returns>
    internal (int Removed, int StillThere)? RemoveLinksIn(
        SweptFolder folder, bool isOwned, IReadOnlySet<string>? recorded = null)
    {
        var names = NamesIn(folder.Path, folder.RemoteId).ToList();
        if (isOwned && !names.Any(name => recorded is null
            ? name.Kept is TreeNameKept.StillNamedElsewhere or TreeNameKept.NamedByItsSceneAlone
            : name.Kept is TreeNameKept.StillNamedElsewhere
                or TreeNameKept.NamedByItsSceneAlone
                or TreeNameKept.NotComposedHere
                && recorded.Contains(Path.GetFileName(name.Path))))
        {
            return null;
        }

        var removed = 0;
        var stillThere = 0;
        foreach (var (path, _) in names.Where(
            name => name.Kept is null || (!isOwned && name.Kept is TreeNameKept.NamedByItsSceneAlone)))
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
    /// Whether a link of the scene, under any library path, has a file with another name. That name is
    /// taken as the library's own.
    /// </summary>
    internal bool HasAFileInTheLibrary(string remoteId)
        => roots.Read()
            .Select(coveRoot => TreePathGuard.TreeRootUnder(coveRoot) is { } treeRoot
                ? TreePathGuard.EntityFolderIn(treeRoot, remoteId)
                : null)
            .OfType<string>()
            .SelectMany(folder => NamesIn(folder, remoteId))
            .Any(name => name.Kept is TreeNameKept.StillNamedElsewhere);

    /// <summary>
    /// Takes back the links of one scene that are left in its folder under another library path.
    /// Answers how many went, how many the file system did not let go that share their file with a
    /// link in <paramref name="entityFolder"/>, and how many have a file that could not be read.
    /// </summary>
    /// <remarks>
    /// A file that moved on its drive has a link in <paramref name="entityFolder"/> too, and the sweep
    /// keeps both links as long as Cove has the video. One that moved to another drive left a link that is
    /// its only name. Only for a scene that Whisparr records at <paramref name="entityFolder"/>: until it
    /// does, its record of a file can name the old link.
    /// <para>
    /// A link that stayed and is the only name of its file is not in the answer, because
    /// <see cref="Folders"/> finds it. It finds the unread ones too, so a caller that goes on to read
    /// the folders leaves them out.
    /// </para>
    /// </remarks>
    internal (int Removed, int StillThere, int Unread) SweepLeftBehind(
        string remoteId, string entityFolder, IReadOnlyList<string> coveRoots)
    {
        var removed = 0;
        var stillThere = 0;
        var unread = 0;
        HashSet<FileIdentity>? linkedNow = null;
        foreach (var (treeRoot, oldFolder) in OtherFoldersOf(remoteId, entityFolder, coveRoots))
        {
            foreach (var name in TreeLinkPort.NamesIn(oldFolder))
            {
                if (PathText.CandidateUnder(oldFolder, name) is not { } namePath)
                {
                    continue;
                }

                var file = TreeLinkPort.Identify(namePath);
                var kept = TreeLinkRemovalGuard.Decide(oldFolder, namePath, file, clock.GetUtcNow());
                if (kept is TreeNameKept.IdentityCouldNotBeRead)
                {
                    unread++;
                    continue;
                }

                var isTheOnlyName = kept is null;
                if (!isTheOnlyName
                    && !TreeLinkRemovalGuard.IsLeftBehind(
                        oldFolder, namePath, file, linkedNow ??= [.. LinksAmong(FilesIn(entityFolder))]))
                {
                    continue;
                }

                if (TreeLinkPort.Remove(treeRoot, namePath, refusals))
                {
                    removed++;
                }
                else if (!isTheOnlyName && File.Exists(namePath))
                {
                    stillThere++;
                }
            }
        }

        return (removed, stillThere, unread);
    }

    /// <summary>
    /// Takes back those old links of <paramref name="links"/> whose file has another name, which keeps the file.
    /// Answers how many went, and how many the file system did not let go.
    /// </summary>
    /// <remarks>
    /// The count of names does not show that the other one is not the library's, so <see cref="Folders"/>
    /// never finds these. Only once Whisparr accepted an import of another file of the scene, or records one:
    /// while an old link is there, it goes on showing the old file. An old link that is the only name of its
    /// file is left to <see cref="RemoveLinksIn"/>.
    /// </remarks>
    internal (int Removed, int StillThere) RemoveOldLinks(LinkedFolder links)
    {
        var removed = 0;
        var stillThere = 0;
        foreach (var (name, file) in links.OldLinks)
        {
            if (file.Names > 1
                && PathText.FolderOf(links.EntityFolder) is { } treeRoot
                && PathText.CandidateUnder(links.EntityFolder, name) is { } path)
            {
                if (TreeLinkPort.Remove(treeRoot, path, refusals))
                {
                    removed++;
                }
                else if (File.Exists(path))
                {
                    stillThere++;
                }
            }
        }

        return (removed, stillThere);
    }

    private static IEnumerable<(string TreeRoot, string Folder)> OtherFoldersOf(
        string remoteId, string entityFolder, IReadOnlyList<string> coveRoots)
    {
        foreach (var coveRoot in coveRoots)
        {
            if (TreePathGuard.TreeRootUnder(coveRoot) is { } treeRoot
                && TreePathGuard.EntityFolderIn(treeRoot, remoteId) is { } folder
                && !string.Equals(folder, entityFolder, StringComparison.OrdinalIgnoreCase)
                && AreTwoFolders(folder, entityFolder))
            {
                yield return (treeRoot, folder);
            }
        }
    }

    // Cove can have one folder under two library paths. The links in it are then the ones in use.
    private static bool AreTwoFolders(string oldFolder, string entityFolder)
        => TreeLinkPort.IdentifyFolder(oldFolder) is { } old
            && TreeLinkPort.IdentifyFolder(entityFolder) is { } current
            && old != current;

    private static IEnumerable<(string Path, ProbedLink? File)> FilesIn(string folder)
        => TreeLinkPort.NamesIn(folder)
            .Select(name => PathText.CandidateUnder(folder, name))
            .OfType<string>()
            .Select(path => (path, TreeLinkPort.Identify(path)));

    private static IEnumerable<FileIdentity> LinksAmong(IEnumerable<(string Path, ProbedLink? File)> names)
        => names
            .Where(name => name.File is { } file
                && TreePathGuard.IsComposedName(Path.GetFileName(name.Path), file.Identity))
            .Select(name => name.File!.Identity);

    private SweptFolder Read(string treeRoot, string path, string? remoteId)
    {
        var removable = 0;
        var removableOnceDeleted = 0;
        var namedElsewhere = 0;
        var waiting = 0;
        var notComposedHere = 0;
        foreach (var (_, kept) in NamesIn(path, remoteId))
        {
            switch (kept)
            {
                case null:
                    removable++;
                    break;
                case TreeNameKept.NamedByItsSceneAlone:
                    removableOnceDeleted++;
                    break;
                case TreeNameKept.NotComposedHere:
                    notComposedHere++;
                    break;
                case TreeNameKept.WaitingToSettle:
                case TreeNameKept.IdentityCouldNotBeRead:
                    waiting++;
                    break;
                case TreeNameKept.StillNamedElsewhere:
                    namedElsewhere++;
                    break;
                case TreeNameKept.OutsideTheEntityFolder:
                    break;
                default:
                    throw new UnreachableException();
            }
        }

        return new SweptFolder(
            treeRoot, path, remoteId, removable, removableOnceDeleted, namedElsewhere, waiting, notComposedHere);
    }

    private IEnumerable<(string Path, TreeNameKept? Kept)> NamesIn(string folder, string? remoteId)
    {
        var now = clock.GetUtcNow();
        var names = FilesIn(folder).ToList();
        var links = remoteId is not null && names.Any(name => name.File is { Names: > 1 })
            ? LinksOf(remoteId, folder, names)
            : [];
        return names.Select(name => (name.Path, TreeLinkRemovalGuard.Decide(
            folder,
            name.Path,
            name.File,
            now,
            linksOfTheScene: name.File is { } file ? links.GetValueOrDefault(file.Identity, 1) : 1)));
    }

    // How many links the scene has to each file, over its folders under every library path. Two of those
    // paths can lead to one folder.
    private Dictionary<FileIdentity, int> LinksOf(
        string remoteId, string folder, IReadOnlyList<(string Path, ProbedLink? File)> names)
        => OtherFoldersOf(remoteId, folder, roots.Read())
            .DistinctBy(other => TreeLinkPort.IdentifyFolder(other.Folder))
            .SelectMany(other => LinksAmong(FilesIn(other.Folder)))
            .Concat(LinksAmong(names))
            .CountBy(file => file)
            .ToDictionary();
}
