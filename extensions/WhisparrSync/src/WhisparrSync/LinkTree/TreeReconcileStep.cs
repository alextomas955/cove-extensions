using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>What one pass over a scene's files left in the folder this extension owns for it.</summary>
/// <remarks>
/// A null <c>EntityFolder</c> is a pass that built no folder, so the scene is registered without one,
/// under the instance root on the same filesystem as its library folder. <c>Created</c> is false where
/// an earlier pass made the folder.
/// </remarks>
internal sealed record TreeBuild(
    string? EntityFolder,
    bool Created,
    int Linked,
    int AlreadyThere,
    int OnAnotherDevice,
    int Refused)
{
    /// <summary>A pass that built no folder and linked nothing.</summary>
    internal static TreeBuild Nothing { get; } = new(null, false, 0, 0, 0, 0);
}

/// <summary>
/// Gives one scene a folder of its own with a second name in it for each of its library files.
/// </summary>
/// <remarks>
/// A link is named after the identity of the file it points at. So a file that either side renamed
/// keeps its link: the attempt answers that the name is already there, and no second name is made.
/// <para>
/// A file that already has a second name is first looked for in the folder. Some filesystems report
/// a new volume number after a restart, so the name composed now can differ from the one an earlier
/// pass gave the same file.
/// </para>
/// <para>
/// The attempt is what asks the question. A reading taken first and a link made after would answer
/// about two moments, and the link itself already refuses to overwrite.
/// </para>
/// <para>
/// One instance per scope. It remembers which tree roots it has written the host's ignore file at, so a
/// run writes one per library root rather than one per scene.
/// </para>
/// </remarks>
internal sealed class TreeReconcileStep(FileRefusalLog refusals)
{
    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Builds the folder <paramref name="remoteId"/> names under <paramref name="coveRoot"/> and
    /// links each of <paramref name="libraryFiles"/> into it.
    /// </summary>
    /// <remarks>
    /// Every file is one the scene has under <paramref name="coveRoot"/>. The link to a file on another
    /// device is refused and counted, and nothing is copied.
    /// </remarks>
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

        // Before anything is linked, and at the tree root rather than in the folder of the scene: the
        // file keeps the host's scan out of everything below it, and a link that landed first
        // could be discovered as a second copy of a file the library already holds.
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

        var linked = 0;
        var alreadyThere = 0;
        var onAnotherDevice = 0;
        var refused = 0;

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
                    continue;
                }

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
            // Stopped rather than failed: what was linked before the stop is a second name for a
            // file the library holds and there is nothing to undo. The pass answers what it did,
            // and the caller's next act on the same token is what ends the run.
        }

        return new TreeBuild(
            entityFolder,
            folder is FolderEnsured.Created,
            linked,
            alreadyThere,
            onAnotherDevice,
            refused);
    }

    private static bool AlreadyLinked(string entityFolder, string linkPath, FileIdentity identity)
        => TreeLinkPort.NamesIn(entityFolder).Any(name =>
            TreePathGuard.IsComposedName(name, identity)
            && string.Equals(
                Path.GetExtension(name), Path.GetExtension(linkPath), StringComparison.OrdinalIgnoreCase)
            && PathText.CandidateUnder(entityFolder, name) is { } path
            && TreeLinkPort.Identify(path)?.Identity == identity);
}
