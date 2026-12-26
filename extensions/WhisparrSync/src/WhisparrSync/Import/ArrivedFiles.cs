using WhisparrSync.Linking;
using WhisparrSync.Paths;

namespace WhisparrSync.Import;

// Where the file of one delivery is, as Cove reads it, and which file of the library it is already.
internal sealed class ArrivedFiles(
    ReportedRootPort reportedRoots, LibraryRoots libraryRoots, CoveLibraryPort library, FileRefusalLog refusals)
{
    // RootsRead is false where the instance's root folders could not be read, which the reading alone
    // cannot tell from an instance that has none.
    internal async Task<(PathCandidateReading Reading, bool RootsRead)> ReadAsync(
        string reportedPath, CancellationToken ct)
    {
        var declared = await reportedRoots.ReadAsync(ct).ConfigureAwait(false);
        return (ReadingOf(reportedPath, [.. (declared ?? []).Select(root => root.Path)]), declared is not null);
    }

    // The tree sits at the top of a Cove library folder, and a Whisparr root folder may be a folder
    // inside that one. A file in the tree is then under no root the instance declares, and the folder
    // holding the tree stands in for one.
    //
    // That folder is read out of a caller-supplied path, so it counts only where it holds a declared
    // root, and it is never the root a refusal is stored or logged under.
    private PathCandidateReading ReadingOf(string reportedPath, IReadOnlyList<string> declared)
    {
        var ownRoots = libraryRoots.Read();
        var reading = PathCandidateGuard.Read(reportedPath, declared, ownRoots);
        if (reading.Refusal is not PathCandidateRefusal.PathOutsideEveryReportedRoot
            || TreePathGuard.FolderHoldingTheTreeIn(reportedPath) is not { } holdingTheTree
            || !declared.Any(root => PathText.TailBelow(root, holdingTheTree) is not null))
        {
            return reading;
        }

        var inTheTree = PathCandidateGuard.Read(reportedPath, [holdingTheTree], ownRoots);
        return inTheTree with { ReportingRoots = [] };
    }

    internal bool IsInsideATree(string path) => TreePathGuard.IsInsideATree(path, libraryRoots.Read());

    // Whisparr reports a link Cove gave it as if it had imported a new file. Its bytes are in the library
    // already, so registering it would add a second row for one file. Only a link Cove made has the
    // identity of its own file as its name, so a real download into the same folder is still an arrival.
    internal bool IsALinkComposedHere(string path)
        => IsInsideATree(path)
            && TreeLinkPort.Identify(path) is { } file
            && TreePathGuard.IsComposedName(PathText.LeafOf(path), file.Identity);

    // Null where there is no file to size.
    internal static long? SizeAt(string path) => ImportPathPort.Probe(path).Size;

    // How far the instance's clock and Cove's can be apart. A replacement for a damaged file arrives
    // later than this after it.
    private static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(5);

    // Same is the item's file made from this arrival, where it holds one. Beside is a path the item
    // already holds, whose folder a new file goes in.
    internal readonly record struct HeldFiles(HeldName? Same, string? Beside);

    // The file of an earlier delivery can have been renamed or moved since, so the arrival is compared
    // with the files the item holds before it is given a name. A new name for a file the item already
    // holds would be registered as a second one.
    //
    // A move to another drive copies the file, so its identity changes and its size does not. Two
    // mounts of one drive also copy, and report one volume. The size alone does not settle it: the same
    // release can be downloaded again to replace a damaged file. A file made from this arrival was added
    // to the library after the instance recorded the import, and the damaged one before it. The modified
    // time cannot tell them apart, because Renamer's copy to another drive gets a new one.
    //
    // The size is the one the library recorded and not one read at the held path, where no file is
    // while Renamer moves it.
    internal async Task<HeldFiles> HeldFileOfAsync(
        ImportCandidate candidate, string path, int? repointedTo, CancellationToken ct)
    {
        IReadOnlyList<HeldName> held =
            repointedTo is { } item && IsInsideATree(path)
                ? await library.HeldNamesOfAsync(item, ct).ConfigureAwait(false)
                : [];
        if (held.Count > 0 && TreeLinkPort.Identify(path) is { } arrival)
        {
            if (held.FirstOrDefault(name => arrival.Equals(TreeLinkPort.Identify(name.Path)))
                is { } sameFile)
            {
                return new HeldFiles(sameFile, null);
            }

            if (candidate.RecordedAt is { } recordedAt
                && SizeAt(path) is { } size
                && held.FirstOrDefault(name => name.AddedAtUtc >= recordedAt - ClockDifference
                    && name.Size == size) is { } movedFile)
            {
                return new HeldFiles(movedFile, null);
            }
        }

        return new HeldFiles(null, held.Count > 0 ? held[0].Path : null);
    }

    // Where the library keeps a new file, or null where it cannot be placed.
    internal string? Placed(string path, string? beside, CancellationToken ct)
        => ArrivalPlacementStep.Place(path, libraryRoots.Read(), beside, refusals, ct);
}
