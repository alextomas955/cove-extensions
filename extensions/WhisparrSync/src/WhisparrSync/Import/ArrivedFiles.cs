using Cove.Core.Common;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.LinkTree;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal sealed class ArrivedFiles(
    ReportedRootPort reportedRoots,
    WhisparrTargets targets,
    FolderAddressPort addressing,
    LibraryRoots libraryRoots,
    CoveLibraryPort library,
    FileRefusalLog refusals)
{
    // RootsRead is false where Whisparr's root folders could not be read, which is not the same as
    // having none.
    internal async Task<(PathCandidateReading Reading, bool RootsRead)> ReadAsync(
        string reportedPath, CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return (ReadingOf(reportedPath, []), false);
        }

        var declared = await reportedRoots.ReadAsync(instance, ct).ConfigureAwait(false);
        var reading = ReadingOf(reportedPath, [.. (declared ?? []).Select(root => root.Path)]);
        return (
            reading.Refusal is null
                ? reading with { Candidates = await LocatedAsync(instance, reportedPath, reading.Candidates, ct).ConfigureAwait(false) }
                : reading,
            declared is not null);
    }

    /// <summary>
    /// Where the file Whisparr reports is in Cove's library, whether it is there or not. Only the library
    /// path that is known to match counts, so the answer is empty where none is, and never a guess.
    /// </summary>
    internal async Task<IReadOnlyList<string>> PlacesOfAsync(string reportedPath, CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return [];
        }

        var agreed = await AgreedRootsAsync(instance, ct).ConfigureAwait(false);

        // Where these paths nest in Whisparr, the file is in the deepest one.
        var deepest = PathText.MostSpecificRoot(
            reportedPath, [.. agreed.Select(root => root.InstancePath).OfType<string>()]);
        return KnownPlaces(reportedPath, agreed.Where(root => root.InstancePath == deepest));
    }

    // A Whisparr root folder can be a folder inside a library path, and what is below it is then not
    // directly below the library path. Where Whisparr holds a file of the library path, its place
    // there is known. No other path is tried then, because a file there can be a different one. Where the
    // file is not there, a library path without a video is tried, because nothing can show its path in
    // Whisparr yet.
    //
    // Without such a file, both programs can still use the same path.
    //
    // On Windows, Whisparr and Cove can spell one folder in two ways.
    private async Task<IReadOnlyList<string>> LocatedAsync(
        WhisparrInstance instance, string reportedPath, IReadOnlyList<string> belowARootFolder, CancellationToken ct)
    {
        var agreed = await AgreedRootsAsync(instance, ct).ConfigureAwait(false);
        var known = KnownPlaces(reportedPath, agreed);
        if (known.Exists(path => FilePathPort.Probe(path).Exists))
        {
            return known;
        }

        if (known.Count > 0)
        {
            var withoutAVideo = agreed.Where(root => root.Refusal is FolderAgreementRefusal.NoFileToProbeWith);
            return [.. known
                .Concat(belowARootFolder.Where(
                    path => withoutAVideo.Any(root => PathText.TailBelow(path, root.CoveRoot) is not null)))
                .Distinct(FilesystemPaths.PathComparer)];
        }

        return [.. belowARootFolder
            .Concat(libraryRoots.Read().Select(root => Moved(reportedPath, root, root)).OfType<string>())
            .Distinct(FilesystemPaths.PathComparer)];
    }

    private Task<IReadOnlyList<AddressedFolder>> AgreedRootsAsync(WhisparrInstance instance, CancellationToken ct)
        => addressing.AgreedRootsAsync(instance, libraryRoots.Read(), ct);

    private static List<string> KnownPlaces(string reportedPath, IEnumerable<AddressedFolder> agreed)
        => [.. agreed
            .Select(root => root.InstancePath is { } spelled ? Moved(reportedPath, spelled, root.CoveRoot) : null)
            .OfType<string>()
            .Distinct(FilesystemPaths.PathComparer)];

    private static string? Moved(string path, string from, string to)
        => PathText.TailBelow(path, from) is { } tail ? PathText.CandidateUnder(to, tail) : null;

    // The tree is at the top of a Cove library folder, and a Whisparr root folder may be a folder
    // inside that one. A file in the tree is then under no root folder, and the folder holding the
    // tree stands in for one.
    //
    // That folder comes from a path the caller supplied, so it counts only where it holds a
    // declared root, and no refusal is stored or logged under it.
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

    // Whisparr reports a link Cove gave it as a new import. Registering it would add a second row
    // for a file the library has. Only a link Cove made has its file's identity as its name, so a
    // real download into the same folder is still an arrival.
    internal bool IsALinkComposedHere(string path)
        => IsInsideATree(path)
            && TreeLinkPort.Identify(path) is { } file
            && TreePathGuard.IsComposedName(PathText.LeafOf(path), file.Identity);

    internal static long? SizeAt(string path) => FilePathPort.Probe(path).Size;

    // Same is the item's file made from this arrival, where it holds one. Beside is a path the item
    // already holds, whose folder a new file goes in.
    internal readonly record struct HeldFiles(HeldName? Same, string? Beside);

    // The file of an earlier delivery can have been renamed or moved since. A new name for it would
    // be registered as a second file, so the arrival is first compared with the files the item
    // holds.
    //
    // A move to another drive copies the file, so its identity changes and its size does not. Two
    // mounts of one drive also copy, and report one volume. The size alone does not settle it,
    // because the same release can be downloaded again to replace a damaged file. A copy made from
    // this arrival was added to the library after Whisparr recorded the import, and the damaged
    // file before it, by more than the two clocks can differ. The modified time cannot tell them
    // apart, because Renamer's copy gets a new one.
    //
    // The size is the one the library recorded, because no file is at the held path while Renamer
    // moves it.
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
                && held.FirstOrDefault(name => name.AddedAtUtc >= recordedAt - WhisparrSyncConnection.ClockDifference
                    && name.Size == size) is { } movedFile)
            {
                return new HeldFiles(movedFile, null);
            }
        }

        return new HeldFiles(null, held.Count > 0 ? held[0].Path : null);
    }

    // Null where it cannot be placed.
    internal string? Placed(string path, string? beside, CancellationToken ct)
        => ArrivalPlacementStep.Place(path, libraryRoots.Read(), beside, refusals, ct);
}
