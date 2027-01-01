using Cove.Core.Common;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal sealed class ArrivedFiles(
    ReportedRootPort reportedRoots,
    WhisparrTargets targets,
    FolderAddressPort addressing,
    LibraryRoots libraryRoots)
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
    internal async Task<IReadOnlyList<string>> PlacesOfAsync(
        WhisparrInstance instance, string reportedPath, CancellationToken ct)
    {
        var agreed = await AgreedRootsAsync(instance, ct).ConfigureAwait(false);

        // Where these paths nest in Whisparr, the file is in the deepest one.
        var deepest = PathText.MostSpecificRoot(
            reportedPath, [.. agreed.Select(root => root.InstancePath).OfType<string>()]);
        return KnownPlaces(reportedPath, agreed.Where(root => root.InstancePath == deepest));
    }

    // A Whisparr root folder can be a folder inside a library path, and what is below it is then not
    // directly below the library path. Where Whisparr holds a file of the library path, its place
    // there is known. No other path is tried then, because a file there can be a different one. Where the
    // file is not there, a library path without a video on disk is tried, because nothing can show its path
    // in Whisparr yet.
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
            var withoutAVideo = agreed.Where(root => root.Refusal
                is FolderAgreementRefusal.NoFileToProbeWith or FolderAgreementRefusal.NoFileOnDisk);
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

    private PathCandidateReading ReadingOf(string reportedPath, IReadOnlyList<string> declared)
        => PathCandidateGuard.Read(reportedPath, declared, libraryRoots.Read());

    internal static long? SizeAt(string path) => FilePathPort.Probe(path).Size;
}
