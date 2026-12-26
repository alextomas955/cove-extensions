using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>What one pass over the names in an entity's folder did with them.</summary>
/// <remarks>
/// Counts, never names. The folder holds one name per file the entity owns, and an entity reaches
/// the size of the library. Only the counts a run reports are kept.
/// </remarks>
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

/// <summary>Takes back the links in the folders for links whose library files are gone.</summary>
/// <remarks>
/// Its own pass over the folders on disk, apart from the one that builds them. The library no longer names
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

    // One name at a time, straight off the listing: the name is decided from its own
    // identity reading and dropped, so a folder holding a library's worth of names costs the same
    // per name as a folder holding one.
    //
    // Every removal this extension issues is here, behind TreeLinkRemovalGuard, and each one
    // happens inside a pass that goes on to report what it did, so there is no state in which names
    // went and nothing said so.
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
            if (TreeLinkPort.Remove(treeRoot, namePath, refusals) is NameRemoval.Removed)
            {
                removed++;
            }
        }

        return new TreeSweep(removed, waitingToSettle, notComposedHere);
    }
}
