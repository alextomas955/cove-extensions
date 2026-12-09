using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>One entry the run registered: the instance's own id for it, and the path it gave it.</summary>
/// <remarks>
/// The path is carried so a file can be compared against where its entry will be written before
/// anything is sent. A null path is one the instance answered without one.
/// </remarks>
internal sealed record RegisteredScene(int EntityId, string? Path);

internal sealed record ReflectOwnedDecision(bool Act, ReflectOwnedSkipReason? Reason)
{
    internal static ReflectOwnedDecision Acting { get; } = new(true, null);

    internal static ReflectOwnedDecision Skipped(ReflectOwnedSkipReason reason) => new(false, reason);
}

internal enum ReflectOwnedRunOutcome
{
    Completed,

    // Cancelled part-way. What was attached before the stop stays attached.
    Cancelled,
}

// Skipped is null for a run that ran and for one stopped by anything but the linking setting,
// no setting being read on that path. FoldersNotAddressed and EntriesLeftUnderAnotherRoot sit apart
// from FoldersRefused because the instance declined nothing and was never asked. AddressRefusals is
// one line per library root, not per folder, which would grow with the entity and record paths
// nothing needs; AddressedRoots rides beside it because a root that agreed clears its stored
// refusal. RootsCouldNotBeRead leaves every other count zero: no folder was reached.
internal sealed record ReflectOwnedRun(
    ReflectOwnedRunOutcome Outcome,
    int FoldersAttached,
    int FoldersRefused,
    ReflectOwnedSkipReason? Skipped = null,
    int FoldersNotAddressed = 0,
    IReadOnlyList<FolderAddressRefusal>? AddressRefusals = null,
    IReadOnlyList<string>? AddressedRoots = null,
    int EntriesLeftUnderAnotherRoot = 0,
    bool RootsCouldNotBeRead = false,
    // The figure a reader compares against the registered count, which is scenes. A folder count
    // beside it reads as files and understates a run by orders of magnitude.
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
    bool NoIdentifiedScene = false)
{
    // Folds one folder's run into the total a library-wide walk carries. The counts add; the two
    // lists are unioned, because each names a library root and an operator creates those by hand,
    // so neither grows with the library. A cancelled folder makes the whole total cancelled.
    internal ReflectOwnedRun Plus(ReflectOwnedRun other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return new ReflectOwnedRun(
            other.Outcome is ReflectOwnedRunOutcome.Cancelled ? other.Outcome : Outcome,
            FoldersAttached + other.FoldersAttached,
            FoldersRefused + other.FoldersRefused,
            Skipped ?? other.Skipped,
            FoldersNotAddressed + other.FoldersNotAddressed,
            Union(AddressRefusals, other.AddressRefusals, refusal => refusal.CoveRoot),
            Union(AddressedRoots, other.AddressedRoots, root => root),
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
            NoIdentifiedScene || other.NoIdentifiedScene);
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

// The count travels with the entries because the entries reach the instance through an early
// continue when there are none, and a count carried elsewhere would be lost exactly on the batch
// whose every file was left out.
internal sealed record PlannedFiles(JsonArray? Entries, int LeftUnderAnotherRoot);

// Without the hard-link decision every attached file would be copied in full: the import mode that
// links is labelled a copy, copies when it cannot link, and reports no distinct outcome for it.
// The instance offers no mode that only links. An unreadable setting therefore answers skipped,
// not act, which is stricter than the instance's default; acting on a setting nobody read is how a
// silent full copy happens.
//
// Quality and languages are the instance's own reading of each file, read one file at a time,
// never composed: the submit path refuses a row missing either. Nothing outlives one batch.
internal static class ReflectOwnedPlanner
{
    // How many of a folder's files one import carries. The reads that compose them cost about a
    // second each, and they are held in memory until the import goes, so a folder of a few thousand
    // would read for half an hour, show nothing while it did, and lose all of it on a stop.
    internal const int FilesAttachedAtOnce = 100;

    internal const string HardLinkSetting = "copyUsingHardlinks";

    // The naming resource's members renaming is read under, one per kind of entry this product
    // attaches files to. Any of them on renames the file, so they are taken together and refused
    // where one of them could not be read. The jav member is not read: this product attaches no file
    // to a jav item.
    private static readonly string[] RenamingMembers = ["renameMovies", "renameScenes"];

    // Two readings, and the linking one answers first, so an instance failing both reports what it
    // reported before the naming one existed rather than a reason that changed under a reader.
    internal static ReflectOwnedDecision Decide(
        string? mediaManagement, string? naming)
    {
        var linking = LinksIntoPlace(mediaManagement);

        return linking.Act ? LeavesNamesAlone(naming) : linking;
    }

    // Whether the naming body is worth a request at all. The linking reading answers first, so a
    // refusal it already reached costs no second read.
    internal static bool NeedsTheNamingReading(string? mediaManagement)
        => LinksIntoPlace(mediaManagement).Act;

    private static ReflectOwnedDecision LinksIntoPlace(string? mediaManagement)
    {
        if (WhisparrPayloadReader.ObjectIn(mediaManagement) is not { } settings
            || settings[HardLinkSetting] is not JsonValue setting
            || !setting.TryGetValue<bool>(out var linksIntoPlace))
        {
            return ReflectOwnedDecision.Skipped(ReflectOwnedSkipReason.HardLinkSettingUnreadable);
        }

        return linksIntoPlace
            ? ReflectOwnedDecision.Acting
            : ReflectOwnedDecision.Skipped(ReflectOwnedSkipReason.HardLinksOff);
    }

    // With renaming on, the instance moves every file out of the folder this product named and into
    // a format of its own, or fails the attach, because with a new name to write the import is no
    // longer in place.
    //
    // Every member read has to answer. A body that answered none of them folds to null and refuses,
    // rather than to an off nobody read.
    private static ReflectOwnedDecision LeavesNamesAlone(string? naming)
    {
        var settings = WhisparrPayloadReader.ObjectIn(naming);
        bool? renaming = null;
        foreach (var member in RenamingMembers)
        {
            if (settings?[member] is not JsonValue setting
                || !setting.TryGetValue<bool>(out var renames))
            {
                return ReflectOwnedDecision.Skipped(
                    ReflectOwnedSkipReason.RenameSettingUnreadable);
            }

            renaming = (renaming ?? false) || renames;
        }

        return renaming switch
        {
            true => ReflectOwnedDecision.Skipped(ReflectOwnedSkipReason.RenamingOn),
            false => ReflectOwnedDecision.Acting,
            null => ReflectOwnedDecision.Skipped(ReflectOwnedSkipReason.RenameSettingUnreadable),
        };
    }

    // One folder's files, composed from what the library owns rather than from a listing of the
    // directory. The instance answers a folder listing only once it has walked and parsed every
    // entry in it, which is slow on a large directory and answers about files the reader does not
    // own; this asks about the files the reader does own and nothing else.
    //
    // The quality and the languages are the instance's own reading of each file, never composed
    // here. A file it reads no quality for is left out rather than sent with one nobody stated.
    internal static IAsyncEnumerable<PlannedFiles> ComposedFilesAsync(
        string instanceFolder,
        IReadOnlyDictionary<string, RegisteredScene> identified,
        IReadOnlyList<string> instanceRoots,
        Func<OwnedFilePlacement, CancellationToken, Task<WhisparrResponse?>> readFile,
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
        Func<OwnedFilePlacement, CancellationToken, Task<WhisparrResponse?>> readFile,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (identified.Count == 0)
        {
            yield break;
        }

        var folderName = FolderNameOf(instanceFolder);
        var files = new JsonArray();
        var attached = 0;
        var leftUnderAnotherRoot = 0;
        foreach (var (fileName, scene) in identified)
        {
            ct.ThrowIfCancellationRequested();

            var path = PathCandidateGuard.CandidateUnder(instanceFolder, fileName);
            if (path is null)
            {
                continue;
            }

            if (UnderDifferentRoots(path, scene.Path, instanceRoots))
            {
                leftUnderAnotherRoot++;
                continue;
            }

            var read = await readFile(new OwnedFilePlacement(path, scene.EntityId), ct)
                .ConfigureAwait(false);
            if (ReadingOf(read?.Body) is not { } stated)
            {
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

            yield return new PlannedFiles(files, leftUnderAnotherRoot);
            files = [];
            attached = 0;
            leftUnderAnotherRoot = 0;
        }

        if (attached > 0 || leftUnderAnotherRoot > 0)
        {
            yield return new PlannedFiles(attached == 0 ? null : files, leftUnderAnotherRoot);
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

    private static string FolderNameOf(string instanceFolder)
    {
        var trimmed = instanceFolder.TrimEnd('/');
        var cut = trimmed.LastIndexOf('/');
        return cut < 0 ? trimmed : trimmed[(cut + 1)..];
    }

    // The linking import mode copies the whole file whenever source and destination are not on one
    // filesystem, whatever the hard-link setting says, and reports it as a successful import with
    // no distinct outcome. Nothing downstream can tell a link from terabytes of copied bytes.
    //
    // Compared by declared root rather than by device, a conservative stand-in: two roots on one
    // device cost a link that would have been safe, and no arrangement costs data. Where either
    // path sits under no declared root there is no comparison to make and the entry stays. The
    // most specific containing root answers for each path. Roots nest, and an instance declaring a
    // parent and two children under it is the arrangement this guard exists for: taking the first
    // declared root would answer the parent for both paths and see one root where there are two.
    private static bool UnderDifferentRoots(
        string? filePath, string? entryPath, IReadOnlyList<string> instanceRoots)
    {
        var file = RootOf(filePath, instanceRoots);
        var entry = RootOf(entryPath, instanceRoots);

        return file is not null
            && entry is not null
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
