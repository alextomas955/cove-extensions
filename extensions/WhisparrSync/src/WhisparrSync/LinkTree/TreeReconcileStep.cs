using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// A null <c>EntityFolder</c> is a pass that built no folder. The scene is then registered without
/// one, under the Whisparr root on the same file system as its library folder. <c>Library</c> has every file
/// that was read, linked or not. <c>NamesBefore</c> has the names that were in the folder before that.
/// </summary>
internal sealed record TreeBuild(
    string? EntityFolder,
    bool Created,
    int Linked,
    int AlreadyThere,
    int OnAnotherDevice,
    int Refused,
    SceneFilesRead Library,
    IReadOnlyList<string> NamesBefore)
{
    internal static TreeBuild Nothing { get; } =
        new(null, false, 0, 0, 0, 0, new SceneFilesRead(new HashSet<FileIdentity>(), All: false), []);
}

/// <summary>
/// Gives one scene a folder of its own with a second name in it for each of its library files.
/// </summary>
/// <remarks>
/// A file that already has a second name is first looked for in the folder, because some file
/// systems report a new volume number after a restart and the name composed now can then differ
/// from its link's.
/// <para>One instance per scope: it remembers the tree roots it has written Cove's ignore file
/// at.</para>
/// </remarks>
internal sealed class TreeReconcileStep(FileRefusalLog refusals)
{
    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Every file has to be one the scene has under <paramref name="coveRoot"/>. A file on another
    /// device is counted and never copied.
    /// </summary>
    internal async Task<TreeBuild> BuildAsync(
        string coveRoot,
        string remoteId,
        IAsyncEnumerable<string> libraryFiles,
        CancellationToken ct)
    {
        if (TreePathGuard.TreeRootUnder(coveRoot) is not { } treeRoot
            || TreePathGuard.EntityFolderIn(treeRoot, remoteId) is not { } entityFolder)
        {
            return TreeBuild.Nothing;
        }

        // Before anything is linked, or Cove's scan could find a link as a second copy of a file
        // the library already holds.
        if (!_ignored.Contains(treeRoot) && !TreeLinkPort.WriteIgnore(treeRoot, refusals))
        {
            return TreeBuild.Nothing;
        }

        _ignored.Add(treeRoot);

        var folder = TreeLinkPort.EnsureFolder(entityFolder, refusals);
        if (folder is FolderEnsured.NotThere)
        {
            return TreeBuild.Nothing;
        }

        string[] namesBefore = [.. TreeLinkPort.NamesIn(entityFolder)];
        var linked = 0;
        var alreadyThere = 0;
        var onAnotherDevice = 0;
        var refused = 0;
        var read = new HashSet<FileIdentity>();
        var allRead = true;

        try
        {
            await foreach (var libraryFile in libraryFiles.WithCancellation(ct).ConfigureAwait(false))
            {
                ct.ThrowIfCancellationRequested();

                if (TreeLinkPort.Identify(libraryFile) is not { } file
                    || TreePathGuard.LinkPathIn(entityFolder, file.Identity, libraryFile)
                        is not { } linkPath)
                {
                    refused++;
                    allRead = false;
                    continue;
                }

                read.Add(file.Identity);
                var outcome = file.Names > 1 && AlreadyLinked(entityFolder, linkPath, file.Identity)
                    ? LinkOutcome.NameAlreadyThere
                    : TreeLinkPort.Link(libraryFile, linkPath, refusals);
                switch (outcome)
                {
                    case LinkOutcome.Linked:
                        linked++;
                        break;
                    case LinkOutcome.NameAlreadyThere:
                        alreadyThere++;
                        break;
                    case LinkOutcome.OnAnotherDevice:
                        onAnotherDevice++;
                        break;
                    case LinkOutcome.SourceNotThere:
                    case LinkOutcome.Refused:
                        refused++;
                        break;
                    default:
                        throw new UnreachableException();
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Answers what was linked before the stop. The caller's next act on the same token ends
            // the run.
            allRead = false;
        }

        return new TreeBuild(
            entityFolder,
            folder is FolderEnsured.Created,
            linked,
            alreadyThere,
            onAnotherDevice,
            refused,
            new SceneFilesRead(read, allRead),
            namesBefore);
    }

    private static bool AlreadyLinked(string entityFolder, string linkPath, FileIdentity identity)
        => TreeLinkPort.NamesIn(entityFolder).Any(name =>
            TreePathGuard.IsComposedName(name, identity)
            && string.Equals(
                Path.GetExtension(name), Path.GetExtension(linkPath), StringComparison.OrdinalIgnoreCase)
            && PathText.CandidateUnder(entityFolder, name) is { } path
            && TreeLinkPort.Identify(path)?.Identity == identity);
}
