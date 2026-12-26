using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using WhisparrSync.Addressing;
using WhisparrSync.Import;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>One entry the run registered: the instance's own id for it, and the path it gave it.</summary>
/// <remarks>
/// The path is carried so a file can be compared against where its entry will be written before
/// anything is sent. A null path is one the instance answered without one.
/// </remarks>
internal sealed record RegisteredScene(int EntityId, string? Path);

internal enum ReflectOwnedRunOutcome
{
    Completed,

    // Cancelled part-way. What was attached before the stop stays attached.
    Cancelled,
    // Whisparr stopped answering part way, so the scenes after it were not handed over.
    StoppedAnswering,
}

// FoldersNotAddressed and EntriesLeftUnderAnotherRoot sit apart
// from FoldersRefused because the instance declined nothing and was never asked. AddressRefusals is
// one line per library root, not per folder, which would grow with the entity and record paths
// nothing needs. RootsCouldNotBeRead leaves every other count zero: no folder was reached.
internal sealed record ReflectOwnedRun(
    ReflectOwnedRunOutcome Outcome,
    int FoldersAttached,
    int FoldersRefused,
    int FoldersNotAddressed = 0,
    IReadOnlyList<FolderAddressRefusal>? AddressRefusals = null,
    int EntriesLeftUnderAnotherRoot = 0,
    bool RootsCouldNotBeRead = false,
    // The figure a reader compares against the registered count, which is scenes. A folder count
    // beside it reads as files and understates a run by orders of magnitude. A file the instance
    // already held is counted as one it holds, though the run did not send it.
    int FilesAttached = 0,
    // Identified scenes the instance holds no entry for, so none of their files were handed over.
    // Counted rather than dropped: a run that attached nothing and reported only a zero reads as an
    // entity holding nothing to hand over.
    int ScenesWithoutAnEntry = 0,
    // Names in an entity's own folder that this product did not put there, which it therefore
    // leaves alone. A count rather than a list: a reader is told the folder holds them and the log
    // carries the rest.
    int NamesNotComposedHere = 0,
    // Names this product wrote and has taken back, because no library file answers to them any
    // more. Each one freed a file's bytes, so a reader is told the figure whatever else the run did.
    int LinksRemoved = 0,
    // Names whose file changed too recently to decide about, left where they are for the next run.
    int LinksWaiting = 0,
    // Entities this run gave a folder of its own and registered there. An entity with a folder is
    // one the instance accepted at a path of this product's choosing rather than one of the reader's.
    int EntitiesGivenAFolder = 0,
    // Second names made, and second names already there from an earlier run. Apart, because the
    // first is what this run did and the second is what it found done.
    int LinksMade = 0,
    int LinksAlreadyThere = 0,
    // Files the folder for their entity is not on the drive of. Nothing is copied for one, so a
    // reader is told rather than left with a file the instance never records.
    int LinksOnAnotherDevice = 0,
    // Files the filesystem gave no second name for, and files whose identity could not be read.
    // Both leave the entity's folder short of the file, so a run reporting only the names it did
    // make reads as a clean pass over a library it linked none of.
    int LinksRefused = 0,
    // Files handed to the instance that it would not record. A folder is handed over a batch at a
    // time, so a folder can attach one batch and have another refused, and counting only what
    // landed reads as a folder recorded whole.
    int FilesRefused = 0,
    // Library roots no folder could be built under. One line per root, not per entity: a root that
    // cannot be written under refuses every entity beneath it, and a line per entity would grow
    // with the library.
    IReadOnlyList<string>? RootsWithNoTree = null,
    // The entity's files were walked and none of them belongs to a scene carrying an identifier in
    // the instance's metadata source, so there was nothing to read an entry for.
    bool NoIdentifiedScene = false,
    // Performers credited on the entity's scenes that the run made visible in Whisparr.
    int PerformersListed = 0,
    // The listing step stopped before it reached every performer it meant to list, or never read
    // the entity's catalogue at all.
    bool PerformersNotAllListed = false,
    // Files Whisparr stated no quality for, or gave no answer about. An import needs a quality, so
    // none of them was handed over.
    int FilesNotRead = 0,
    // Library paths, as the instance spells them, that no root folder of the instance reaches, so no
    // file in them was handed over. One line per library path, not per folder.
    IReadOnlyList<string>? LibraryPathsWithNoRootFolder = null)
{
    // A file whose scene has no usable ID, or no entry in the instance, is not one of these: there
    // was nothing to link it to.
    internal bool LeftFilesUnlinked
        => RootsCouldNotBeRead
            || FoldersRefused > 0
            || AddressRefusals is { Count: > 0 }
            || RootsWithNoTree is { Count: > 0 }
            || LibraryPathsWithNoRootFolder is { Count: > 0 }
            || EntriesLeftUnderAnotherRoot > 0
            || LinksOnAnotherDevice > 0
            || LinksRefused > 0
            || FilesRefused > 0
            || FilesNotRead > 0;

    // Folds one folder's run into the total a library-wide walk carries. The counts add; the
    // lists are unioned, because each names a library root and an operator creates those by hand,
    // so neither grows with the library. A folder that stopped makes the whole total stopped.
    internal ReflectOwnedRun Plus(ReflectOwnedRun other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return new ReflectOwnedRun(
            other.Outcome is ReflectOwnedRunOutcome.Completed ? Outcome : other.Outcome,
            FoldersAttached + other.FoldersAttached,
            FoldersRefused + other.FoldersRefused,
            FoldersNotAddressed + other.FoldersNotAddressed,
            Union(AddressRefusals, other.AddressRefusals, refusal => refusal.CoveRoot),
            EntriesLeftUnderAnotherRoot + other.EntriesLeftUnderAnotherRoot,
            RootsCouldNotBeRead || other.RootsCouldNotBeRead,
            FilesAttached + other.FilesAttached,
            ScenesWithoutAnEntry + other.ScenesWithoutAnEntry,
            NamesNotComposedHere + other.NamesNotComposedHere,
            LinksRemoved + other.LinksRemoved,
            LinksWaiting + other.LinksWaiting,
            EntitiesGivenAFolder + other.EntitiesGivenAFolder,
            LinksMade + other.LinksMade,
            LinksAlreadyThere + other.LinksAlreadyThere,
            LinksOnAnotherDevice + other.LinksOnAnotherDevice,
            LinksRefused + other.LinksRefused,
            FilesRefused + other.FilesRefused,
            Union(RootsWithNoTree, other.RootsWithNoTree, root => root),
            NoIdentifiedScene || other.NoIdentifiedScene,
            PerformersListed + other.PerformersListed,
            PerformersNotAllListed || other.PerformersNotAllListed,
            FilesNotRead + other.FilesNotRead,
            Union(
                LibraryPathsWithNoRootFolder, other.LibraryPathsWithNoRootFolder, path => path));
    }

    private static IReadOnlyList<T>? Union<T>(
        IReadOnlyList<T>? held, IReadOnlyList<T>? arrived, Func<T, string> keyed)
    {
        if (held is null || held.Count == 0)
        {
            return arrived;
        }

        if (arrived is null || arrived.Count == 0)
        {
            return held;
        }

        var byKey = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var entry in held.Concat(arrived))
        {
            byKey.TryAdd(keyed(entry), entry);
        }

        return [.. byKey.Values];
    }
}

// The counts travel with the entries because the entries reach the instance through an early
// continue when there are none, and a count carried elsewhere would be lost exactly on the batch
// whose every file was left out. Unread is a file whose read got no answer, which a later try may
// get.
internal sealed record PlannedFiles(
    JsonArray? Entries, int LeftUnderAnotherRoot, int NotRead = 0, bool Unread = false);

// The hard-link and folder rename settings are read by the setup check before a run starts, and a
// run whose check is not ready never reaches this planner.
//
// Quality and languages are the instance's own reading of each file, read one file at a time,
// never composed: the submit path refuses a row missing either. Nothing outlives one batch.
internal static class ReflectOwnedPlanner
{
    // How many of a folder's files one import carries. The reads that compose them cost about a
    // second each, and they are held in memory until the import goes, so a folder of a few thousand
    // would read for half an hour, show nothing while it did, and lose all of it on a stop.
    internal const int FilesAttachedAtOnce = 100;

    // One folder's files, composed from what the library owns rather than from a listing of the
    // directory. The instance answers a folder listing only once it has walked and parsed every
    // entry in it, which is slow on a large directory and answers about files the reader does not
    // own; this asks about the files the reader does own and nothing else.
    //
    // The quality and the languages are the instance's own reading of each file, never composed
    // here. A file it reads no quality for is counted and left out rather than sent with one nobody
    // stated.
    internal static IAsyncEnumerable<PlannedFiles> ComposedFilesAsync(
        string instanceFolder,
        IReadOnlyDictionary<string, RegisteredScene> identified,
        IReadOnlyList<string> instanceRoots,
        Func<string, CancellationToken, Task<WhisparrResponse?>> readFile,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceFolder);
        ArgumentNullException.ThrowIfNull(identified);
        ArgumentNullException.ThrowIfNull(instanceRoots);
        ArgumentNullException.ThrowIfNull(readFile);

        return ComposingAsync(instanceFolder, identified, instanceRoots, readFile, ct);
    }

    private static async IAsyncEnumerable<PlannedFiles> ComposingAsync(
        string instanceFolder,
        IReadOnlyDictionary<string, RegisteredScene> identified,
        IReadOnlyList<string> instanceRoots,
        Func<string, CancellationToken, Task<WhisparrResponse?>> readFile,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (identified.Count == 0)
        {
            yield break;
        }

        var folderName = PathCandidateGuard.LeafOf(instanceFolder);
        var files = new JsonArray();
        var attached = 0;
        var leftUnderAnotherRoot = 0;
        var notRead = 0;
        var unread = false;
        foreach (var (fileName, scene) in identified)
        {
            ct.ThrowIfCancellationRequested();

            if (PathCandidateGuard.CandidateUnder(instanceFolder, fileName) is not { } candidate)
            {
                continue;
            }

            var path = FolderAgreement.AsTheInstanceSpells(candidate);
            if (UnderDifferentRoots(path, scene.Path, instanceRoots))
            {
                leftUnderAnotherRoot++;
                continue;
            }

            var read = await readFile(path, ct).ConfigureAwait(false);
            if (ReadingOf(read?.Body) is not { } stated)
            {
                notRead++;
                unread |= WhisparrResponse.NotAnswered(read);
                continue;
            }

            // The instance addresses a scene by its own movie id and needs nothing else, so the entry
            // the library identified is complete without anything the instance matched.
            files.Add(new JsonObject
            {
                ["path"] = path,
                ["folderName"] = folderName,
                ["quality"] = stated.Quality.DeepClone(),
                ["languages"] = stated.Languages.DeepClone(),
                ["releaseGroup"] = string.Empty,
                ["indexerFlags"] = 0,
                ["movieId"] = scene.EntityId,
            });
            attached++;

            if (attached < FilesAttachedAtOnce)
            {
                continue;
            }

            yield return new PlannedFiles(files, leftUnderAnotherRoot, notRead, unread);
            files = [];
            attached = 0;
            leftUnderAnotherRoot = 0;
            notRead = 0;
            unread = false;
        }

        if (attached > 0 || leftUnderAnotherRoot > 0 || notRead > 0)
        {
            yield return new PlannedFiles(
                attached == 0 ? null : files, leftUnderAnotherRoot, notRead, unread);
        }
    }

    // What the instance read for the file it was asked about, or null where it read no quality.
    private static (JsonObject Quality, JsonArray Languages)? ReadingOf(string? body)
    {
        if (WhisparrPayloadReader.ArrayIn(body) is not { } rows
            || rows.OfType<JsonObject>().FirstOrDefault() is not { } row
            || row["quality"] is not JsonObject quality
            || !WhisparrBodyProjector.StatesAQuality(quality))
        {
            return null;
        }

        return (quality, row["languages"] as JsonArray ?? []);
    }

    // The linking import mode copies the whole file whenever source and destination are not on one
    // filesystem, whatever the hard-link setting says, and reports it as a successful import with
    // no distinct outcome. Nothing downstream can tell a link from terabytes of copied bytes.
    //
    // Compared by declared root rather than by device, a conservative stand-in: two roots on one
    // device cost a link that would have been safe. A file under no declared root is left where its
    // entry is under one. An entry with no path, or under no declared root, gives nothing to compare
    // with, and the file is sent: a link in an entity's own folder can be under none. The most
    // specific containing root answers for each path. Roots nest, and an instance declaring a
    // parent and two children under it is the arrangement this guard exists for: taking the first
    // declared root would answer the parent for both paths and see one root where there are two.
    private static bool UnderDifferentRoots(
        string? filePath, string? entryPath, IReadOnlyList<string> instanceRoots)
    {
        var file = RootOf(filePath, instanceRoots);
        var entry = RootOf(entryPath, instanceRoots);

        return entry is not null
            && !string.Equals(file, entry, StringComparison.OrdinalIgnoreCase);
    }

    private static string? RootOf(string? path, IReadOnlyList<string> roots)
        => path is null
            ? null
            : roots
                .Where(root => PathCandidateGuard.TailBelow(path, root) is not null)
                .OrderByDescending(root => PathCandidateGuard.Normalize(root).Length)
                .FirstOrDefault();
}
