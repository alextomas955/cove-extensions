using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>What one pass over the names in a scene's folder did with them.</summary>
internal sealed record TreeSweep(
    int Removed,
    int WaitingToSettle,
    int NotComposedHere)
{
    /// <summary>A pass that looked at no name.</summary>
    internal static TreeSweep Nothing { get; } = new(0, 0, 0);

    /// <summary>Folds one folder's pass into the total a pass over the tree carries.</summary>
    internal TreeSweep Plus(TreeSweep other)
        => new TreeSweep(
            Removed + other.Removed,
            WaitingToSettle + other.WaitingToSettle,
            NotComposedHere + other.NotComposedHere);
}

/// <summary>
/// Takes back the links in the folders for links whose library files are gone, or are linked elsewhere now.
/// </summary>
/// <remarks>
/// The first is its own pass over the folders on disk, apart from the one that builds them. The library no longer names
/// a scene whose last file was deleted, and that is the case a removal is for.
/// <para>
/// It reads one name, decides it and forgets it. Whether the library still has the file is the count of
/// names in that one reading.
/// </para>
/// </remarks>
internal sealed class TreeSweepStep(TimeProvider clock, LibraryRoots roots, FileRefusalLog refusals)
{
    // Only for a walk that reached the end of the library. One that stopped has settled nothing about the
    // files it did not reach.
    internal TreeSweep Sweep(CancellationToken ct)
    {
        var swept = TreeSweep.Nothing;
        try
        {
            foreach (var coveRoot in roots.Read())
            {
                if (TreePathGuard.TreeRootUnder(coveRoot) is { } treeRoot)
                {
                    swept = swept.Plus(Swept(treeRoot, ct));
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // What was taken back had no library file, so there is nothing to undo.
        }

        return swept;
    }

    /// <summary>
    /// Takes back the links to the files of one scene that are left in its folder under another library
    /// path of the same drive, and answers how many.
    /// </summary>
    /// <remarks>
    /// A file that moved there has a link in <paramref name="entityFolder"/> too, and the pass over the
    /// trees keeps each of two links for the other. Only for a scene that Whisparr records at
    /// <paramref name="entityFolder"/>: until it does, its record of a file can name the old link.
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
                if (PathText.CandidateUnder(oldFolder, name) is { } namePath
                    && TreeLinkRemovalGuard.IsLeftBehind(
                        oldFolder, namePath, TreeLinkPort.Identify(namePath), linkedNow ??= LinkedIn(entityFolder))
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

    // Every folder in one tree, including the ones this product did not make: the instance imports
    // into a folder of its own naming, and the check leaves every name in one of those
    // where it is.
    private TreeSweep Swept(string treeRoot, CancellationToken ct)
    {
        var swept = TreeSweep.Nothing;
        foreach (var folder in TreeLinkPort.FoldersIn(treeRoot))
        {
            ct.ThrowIfCancellationRequested();

            if (PathText.CandidateUnder(treeRoot, folder) is { } entityFolder)
            {
                swept = swept.Plus(SweptFolder(treeRoot, entityFolder, ct));
            }
        }

        return swept;
    }

    // Every link this extension takes back is taken back in this class, behind TreeLinkRemovalGuard, and
    // inside a pass that goes on to report what it did, so there is no state in which names went and
    // nothing said so.
    private TreeSweep SweptFolder(
        string treeRoot,
        string entityFolder,
        CancellationToken ct)
    {
        // One reading for the folder. A clock read per name would put the names at the end of a
        // long listing under a window a fraction wider than the ones at its start.
        var now = clock.GetUtcNow();
        var removed = 0;
        var waitingToSettle = 0;
        var notComposedHere = 0;

        // A name this pass can settle nothing about is left where it is and not retried inside the
        // pass: one the composition would put outside the folder, one whose identity could not be
        // read, one the library still names elsewhere, and one whose removal was refused.
        foreach (var name in TreeLinkPort.NamesIn(entityFolder))
        {
            ct.ThrowIfCancellationRequested();

            if (PathText.CandidateUnder(entityFolder, name) is not { } namePath)
            {
                continue;
            }

            var kept = TreeLinkRemovalGuard.Decide(
                entityFolder, namePath, TreeLinkPort.Identify(namePath), now);

            switch (kept)
            {
                case TreeNameKept.NotComposedHere:
                    notComposedHere++;
                    continue;
                case TreeNameKept.WaitingToSettle:
                    waitingToSettle++;
                    continue;
                case TreeNameKept.StillNamedElsewhere:
                case TreeNameKept.OutsideTheEntityFolder:
                case TreeNameKept.IdentityCouldNotBeRead:
                    continue;
                case null:
                    break;
                default:
                    throw new UnreachableException();
            }

            // A name nothing holds by the time the removal is issued is not counted with what this
            // pass freed: the listing and the removal are two moments, and only the first of them is
            // this pass's own work.
            if (TreeLinkPort.Remove(treeRoot, namePath, refusals))
            {
                removed++;
            }
        }

        return new TreeSweep(removed, waitingToSettle, notComposedHere);
    }
}
