using System.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>
/// Gives a file the instance downloaded into the tree a name in the library the reader keeps.
/// </summary>
/// <remarks>
/// The tree is invisible to the host's own scan by design, so an item whose only file sits there is
/// outside the reader's layout, beyond anything a rescan would find again, and open to being renamed
/// where the instance still records the old path.
/// <para>
/// The tree name is left alone. The instance records the arrival at the tree path, this gives the
/// same bytes a second name in the library, and the two sides pair by identity the way every other
/// file does. The arrival keeps the name the instance gave it: this extension does not name a
/// reader's files.
/// </para>
/// <para>
/// Whether the item's own folder can take the name is read off the attempt and never off a
/// comparison of declared roots. Two paths under one root can sit on two devices, and the item's
/// folder can be gone or closed to this account, so the platform's refusal is the only reading
/// that is true of the filesystem rather than of the configuration. Any refusal there falls back
/// to the top of the root.
/// </para>
/// <para>
/// A name another file already holds is most often the item's earlier file: an upgrade the
/// instance names without its quality gets the name the earlier download was placed under, and the
/// instance removes only its own name for the earlier file. The arrival then takes the name with
/// its identity added, in the same folder. A link never overwrites, so no attempt replaces a file.
/// </para>
/// <para>
/// Pure, and holds nothing: one arrival costs at most four link attempts and an identity read per
/// name already held, whatever the item or the library holds.
/// </para>
/// </remarks>
internal static class ArrivalPlacementStep
{
    /// <summary>Where <paramref name="arrivalPath"/> belongs, or null where it cannot be placed.</summary>
    /// <remarks>
    /// Null is a refusal, with nothing moved, removed or overwritten. A caller acts on it by
    /// registering nothing and leaving the downloaded file where it is.
    /// <para>
    /// A path in no tree is answered as itself: it is not an arrival, and the caller registers it
    /// where it already is.
    /// </para>
    /// <para>
    /// <paramref name="heldByTheItem"/> reads the file the item this delivery names currently
    /// holds, and is asked only where the answer can change the destination.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="arrivalPath"/> is blank.</exception>
    /// <exception cref="ArgumentNullException">Any other argument is null.</exception>
    internal static async Task<string?> PlaceAsync(
        string arrivalPath,
        IReadOnlyList<string> coveRoots,
        Func<CancellationToken, Task<string?>> heldByTheItem,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(arrivalPath);
        ArgumentNullException.ThrowIfNull(coveRoots);
        ArgumentNullException.ThrowIfNull(heldByTheItem);

        if (TreePathGuard.RootOfTreeHolding(arrivalPath, coveRoots) is not { } coveRoot)
        {
            return arrivalPath;
        }

        var name = PathText.LeafOf(arrivalPath);
        var beside = await BesideTheItemsOwnFileAsync(heldByTheItem, coveRoots, name, ct)
            .ConfigureAwait(false);

        foreach (var destination in Destinations(beside, PathText.CandidateUnder(coveRoot, name)))
        {
            ct.ThrowIfCancellationRequested();

            var attempt = Attempt(arrivalPath, destination);
            if (attempt is Placement.Placed)
            {
                return destination;
            }

            if (attempt is Placement.NotHere)
            {
                continue;
            }

            // The arrival's own identity, not the held file's, so a second delivery of the arrival
            // composes the name the first one placed it under.
            if (TreeLinkPort.Identify(arrivalPath) is not { } arrival
                || FolderOf(destination) is not { } folder
                || PathText.CandidateUnder(
                        folder, TreePathGuard.NameBesideAnother(name, arrival.Identity))
                    is not { } distinct)
            {
                return null;
            }

            switch (Attempt(arrivalPath, distinct))
            {
                case Placement.Placed:
                    return distinct;
                case Placement.HeldByAnother:
                    // A file of the reader's holds the name composed for these bytes, and no
                    // further name would be less of a guess.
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

    // A name already holding the arrival's own bytes is this delivery arriving a second time.
    private static Placement Attempt(string arrivalPath, string destination)
        => TreeLinkPort.Link(arrivalPath, destination) switch
        {
            LinkOutcome.Linked => Placement.Placed,
            LinkOutcome.NameAlreadyThere => HoldsTheSameFile(arrivalPath, destination)
                ? Placement.Placed
                : Placement.HeldByAnother,
            LinkOutcome.SourceNotThere or LinkOutcome.OnAnotherDevice or LinkOutcome.Refused => Placement.NotHere,
            _ => throw new UnreachableException(),
        };

    // The item's own folder first, then the top of the root the tree sits under. Distinct, so a
    // fallback onto a destination the first attempt already refused is not attempted twice.
    private static IEnumerable<string> Destinations(string? beside, string? atTheTopOfTheRoot)
        => new[] { beside, atTheTopOfTheRoot }
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);

    // Where the reader already keeps this item, which is where they would look for another of its
    // files. An item whose own file is itself inside a tree is passed over: placing beside it would
    // leave the arrival where no rescan can reach it, which is the state this step exists to end.
    private static async Task<string?> BesideTheItemsOwnFileAsync(
        Func<CancellationToken, Task<string?>> heldByTheItem,
        IReadOnlyList<string> coveRoots,
        string name,
        CancellationToken ct)
    {
        var held = await heldByTheItem(ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(held)
            || TreePathGuard.IsInsideATree(held, coveRoots)
            || FolderOf(held) is not { } folder
                ? null
                : PathText.CandidateUnder(folder, name);
    }

    private static bool HoldsTheSameFile(string arrivalPath, string destination)
        => TreeLinkPort.Identify(arrivalPath) is { } arrival
            && TreeLinkPort.Identify(destination) is { } there
            && arrival == there;

    // Null for a path with no folder above it to speak of, which is the root itself.
    private static string? FolderOf(string path)
    {
        var normalized = PathText.Normalize(path);
        var cut = normalized.LastIndexOf('/');
        return cut <= 0 ? null : normalized[..cut];
    }
}
