using System.Diagnostics;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;

namespace WhisparrSync.Import;

/// <summary>
/// Gives a file Whisparr downloaded into the tree a second name in the library. Cove's scan never
/// looks in the tree, so without one the file is outside the user's library. The tree name stays,
/// and the two pair by identity.
/// </summary>
/// <remarks>
/// Whether a folder can take the name is decided by trying the link and never by comparing root
/// folders, because two paths under one root can be on two devices.
/// <para>
/// A name another file already holds is most often the item's earlier file: Whisparr can name an
/// upgrade the same and removes only its own name for the earlier one. The arrival then takes the
/// name with its identity added. A link never overwrites, so no attempt replaces a file.
/// </para>
/// </remarks>
internal static class ArrivalPlacementStep
{
    /// <summary>
    /// Null where the file cannot be placed. The caller then registers nothing and leaves the
    /// download where it is. A path in no tree is answered as itself.
    /// </summary>
    /// <remarks>
    /// <paramref name="heldByTheItem"/> is a file of the item this delivery names, null where it
    /// has none.
    /// </remarks>
    internal static string? Place(
        string arrivalPath,
        IReadOnlyList<string> coveRoots,
        string? heldByTheItem,
        FileRefusalLog refusals,
        CancellationToken ct)
    {
        if (TreePathGuard.RootOfTreeHolding(arrivalPath, coveRoots) is not { } coveRoot)
        {
            return arrivalPath;
        }

        var name = PathText.LeafOf(arrivalPath);
        var beside = BesideTheItemsOwnFile(heldByTheItem, coveRoots, name);

        foreach (var destination in Destinations(beside, PathText.CandidateUnder(coveRoot, name)))
        {
            ct.ThrowIfCancellationRequested();

            var attempt = Attempt(arrivalPath, destination, refusals);
            if (attempt is Placement.Placed)
            {
                return destination;
            }

            if (attempt is Placement.NotHere)
            {
                continue;
            }

            // The arrival's own identity, so a second delivery composes the name the first one
            // gave.
            if (TreeLinkPort.Identify(arrivalPath) is not { } arrival
                || PathText.FolderOf(destination) is not { } folder
                || PathText.CandidateUnder(
                        folder, TreePathGuard.NameBesideAnother(name, arrival.Identity))
                    is not { } distinct)
            {
                return null;
            }

            switch (Attempt(arrivalPath, distinct, refusals))
            {
                case Placement.Placed:
                    return distinct;
                case Placement.HeldByAnother:
                    return null;
                case Placement.NotHere:
                    break;
                default:
                    throw new UnreachableException();
            }
        }

        return null;
    }

    private enum Placement
    {
        Placed,
        HeldByAnother,
        NotHere,
    }

    // A name that already holds this file is a second delivery of it.
    private static Placement Attempt(string arrivalPath, string destination, FileRefusalLog refusals)
        => TreeLinkPort.Link(arrivalPath, destination, refusals) switch
        {
            LinkOutcome.Linked => Placement.Placed,
            LinkOutcome.NameAlreadyThere => HoldsTheSameFile(arrivalPath, destination)
                ? Placement.Placed
                : Placement.HeldByAnother,
            LinkOutcome.SourceNotThere or LinkOutcome.OnAnotherDevice or LinkOutcome.Refused => Placement.NotHere,
            _ => throw new UnreachableException(),
        };

    private static IEnumerable<string> Destinations(string? beside, string? atTheTopOfTheRoot)
        => new[] { beside, atTheTopOfTheRoot }
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);

    // An item whose own file is inside a tree is passed over, because a file placed beside it stays
    // out of reach of Cove's scan. So is an item whose folder holds nothing, because a drive that is
    // not mounted leaves its folder so. With a name put there, Cove would take every other file of the
    // drive for deleted.
    private static string? BesideTheItemsOwnFile(
        string? held, IReadOnlyList<string> coveRoots, string name)
        => string.IsNullOrWhiteSpace(held)
            || TreePathGuard.IsInsideATree(held, coveRoots)
            || PathText.FolderOf(held) is not { } folder
            || TreeLinkPort.IsMissingOrEmpty(folder)
                ? null
                : PathText.CandidateUnder(folder, name);

    private static bool HoldsTheSameFile(string arrivalPath, string destination)
        => TreeLinkPort.Identify(arrivalPath) is { } arrival
            && TreeLinkPort.Identify(destination) is { } there
            && arrival == there;
}
