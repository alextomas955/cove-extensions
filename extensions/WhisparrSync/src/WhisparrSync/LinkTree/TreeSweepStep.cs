using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

internal sealed record TreeSweep(
    int Removed,
    int WaitingToSettle,
    int NotComposedHere)
{
    internal static TreeSweep Nothing { get; } = new(0, 0, 0);

    internal TreeSweep Plus(TreeSweep other)
        => new TreeSweep(
            Removed + other.Removed,
            WaitingToSettle + other.WaitingToSettle,
            NotComposedHere + other.NotComposedHere);
}

/// <summary>
/// Takes back the links whose library files are gone, or are linked elsewhere now. A pass of its
/// own over the folders on disk, because the library no longer names a scene whose last file was
/// deleted.
/// </summary>
internal sealed class TreeSweepStep(TimeProvider clock, LibraryRoots roots, FileRefusalLog refusals)
{
    // Only for a walk that reached the end of the library. One that stopped settles nothing about
    // the files it did not reach.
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
    /// Takes back the links to the files of one scene that are left in its folder under another
    /// library path of the same drive, and answers how many.
    /// </summary>
    /// <remarks>
    /// A file that moved there has a link in <paramref name="entityFolder"/> too, and the sweep
    /// keeps each of two links for the other. Only for a scene that Whisparr records at <paramref
    /// name="entityFolder"/>: until it does, its record of a file can name the old link.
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

    // Whisparr imports into folders of its own naming here too. The guard keeps every name in
    // those.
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

    private TreeSweep SweptFolder(
        string treeRoot,
        string entityFolder,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var removed = 0;
        var waitingToSettle = 0;
        var notComposedHere = 0;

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

            if (TreeLinkPort.Remove(treeRoot, namePath, refusals))
            {
                removed++;
            }
        }

        return new TreeSweep(removed, waitingToSettle, notComposedHere);
    }
}
