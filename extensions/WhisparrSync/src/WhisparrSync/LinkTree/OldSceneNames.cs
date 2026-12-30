using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// The folders for links of a scene that a video had before, and the names of the video's files in them.
/// </summary>
/// <remarks>
/// A name goes only where the library's own name of the same file was read just before, in another folder.
/// So it also goes where Whisparr gave it and not this extension. A file that has no name in the library
/// never loses one here.
/// </remarks>
internal sealed class OldSceneNames(LibraryRoots roots, FileRefusalLog refusals)
{
    /// <summary>Whether a path, as Whisparr spells it, is the scene's folder for links.</summary>
    internal static bool IsFolderFor(string remoteId, string reportedPath)
        => TreePathGuard.FolderHoldingTheTreeIn(reportedPath) is { } holding
            && TreePathGuard.TreeRootUnder(holding) is { } treeRoot
            && TreePathGuard.EntityFolderIn(treeRoot, remoteId) is { } folder
            && string.Equals(
                PathText.Canonicalize(PathText.Normalize(reportedPath)), folder, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Removes the names of the video's files. Answers how many went, how many the file system did not let go,
    /// and whether every library file could be read.
    /// </summary>
    /// <param name="remoteId">The scene that the video had.</param>
    /// <param name="ofTheVideo">The library's files of the video.</param>
    internal (int Removed, int StillThere, bool AllRead) Remove(string remoteId, IReadOnlyList<string> ofTheVideo)
    {
        var folders = FoldersOf(remoteId).ToList();
        var removed = 0;
        var stillThere = 0;
        var allRead = true;
        foreach (var libraryFile in ofTheVideo)
        {
            if (TreeLinkPort.FileBehind(libraryFile) is not { } behind
                || TreeLinkPort.Identify(behind) is not { } file)
            {
                allRead = false;
                continue;
            }

            foreach (var (treeRoot, path) in OtherNamesOf(file.Identity, behind, folders))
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

        return (removed, stillThere, allRead);
    }

    /// <summary>Whether a file that Whisparr records for the scene is in one of its folders.</summary>
    internal bool IsThere(string remoteId, string recorded)
        => FoldersOf(remoteId).Any(tree => File.Exists(PathText.CandidateUnder(tree.Folder, recorded)));

    // None in the folder of the library's own name. Two paths can lead to one folder, and a name found there
    // could be that one. Some drives give no file numbers, and every file there would look like this one.
    private static List<(string TreeRoot, string Path)> OtherNamesOf(
        FileIdentity file, string libraryFile, IEnumerable<(string TreeRoot, string Folder)> folders)
    {
        if (file.Number == 0
            || PathText.FolderOf(libraryFile) is not { } above
            || TreeLinkPort.IdentifyFolder(above) is not { } libraryFolder)
        {
            return [];
        }

        return [.. folders
            .Where(tree => TreeLinkPort.IdentifyFolder(tree.Folder) is { } folder && folder != libraryFolder)
            .SelectMany(tree => TreeLinkPort.NamesIn(tree.Folder)
                .Select(name => PathText.CandidateUnder(tree.Folder, name))
                .OfType<string>()
                .Select(path => (tree.TreeRoot, path)))
            .Where(name => TreeLinkPort.Identify(name.path)?.Identity == file)];
    }

    private IEnumerable<(string TreeRoot, string Folder)> FoldersOf(string remoteId)
    {
        foreach (var coveRoot in roots.Read())
        {
            if (TreePathGuard.TreeRootUnder(coveRoot) is { } treeRoot
                && TreePathGuard.EntityFolderIn(treeRoot, remoteId) is { } folder)
            {
                yield return (treeRoot, folder);
            }
        }
    }
}
