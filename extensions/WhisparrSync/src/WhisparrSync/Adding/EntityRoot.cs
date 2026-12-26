using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>The root folder that an add names, chosen from the files of what is being added.</summary>
/// <remarks>
/// The quality profile stays the run-wide value, but the root does not: registering an entity where
/// none of its files sit leaves the instance holding an entry that can never link anything. An entity
/// owning no file keeps the run-wide root, since it has nothing to derive one from. No folder is
/// composed: folders are built for scenes.
/// <para>
/// Cove stores no path on a studio, so the root is counted from the entity's files and only then
/// resolved to an instance root.
/// </para>
/// <para>
/// The instance refuses an add at a path that is not exactly one of its root folders, and a library
/// root need not be one: a root folder can be inside it, or hold it. So the add names the root folder
/// that holds the files. Where none does, it names the first available one inside the library root, and
/// the first one inside it where none is available. The library root's own path is never named.
/// </para>
/// </remarks>
internal sealed class EntityRoot(FolderAddressPort addressing, LibraryRoots libraryRoots)
{
    // The root holding most of the entity's files, with no threshold. A tie takes the root the host's
    // configured order names first, so two runs over one configuration choose the same root. No file
    // is moved and nothing is imported into it.
    //
    // NotReached is the library root the files are in, where Whisparr opens it at no known path.
    internal async Task<(Resolved<AddDefaults> Defaults, FolderAddressRefusal? NotReached)> ComposeAsync(
        WhisparrInstance instance,
        IQueryable<VideoFile> toAdd,
        AddDefaults runWide,
        IReadOnlyList<OfferedRootFolder> offered,
        CancellationToken ct)
    {
        string? chosen = null;
        var atChosen = 0;
        var coveRoots = libraryRoots.Read();
        foreach (var coveRoot in coveRoots)
        {
            var count = await toAdd.CountAsync(StoredPath.IsUnder(coveRoot, coveRoots), ct).ConfigureAwait(false);

            // Strictly greater, so the first root of a tie keeps the choice.
            if (count > atChosen)
            {
                chosen = coveRoot;
                atChosen = count;
            }
        }

        if (chosen is null)
        {
            return (runWide, null);
        }

        var addressed = await addressing.AgreedRootAsync(instance, chosen, ct).ConfigureAwait(false);
        if (addressed.InstancePath is not { } agreed)
        {
            return (
                MonitorRefusalKind.NoAgreedRootForThisEntity,
                addressed.Refusal is { } refusal
                    ? new FolderAddressRefusal(addressed.CoveRoot, refusal, addressed.Tried)
                    : null);
        }

        return (
            await AtTheRootFolderHoldingMostAsync(
                    chosen,
                    atChosen,
                    agreed,
                    runWide,
                    offered,
                    toAdd.Where(StoredPath.IsUnder(chosen, coveRoots)),
                    ct)
                .ConfigureAwait(false),
            null);
    }

    // Files can be in the library root and in none of its root folders: a download for a scene with no
    // file is placed at the top of the library root.
    //
    // One count per root folder inside the library root, and none where there is no such folder.
    private static async Task<Resolved<AddDefaults>> AtTheRootFolderHoldingMostAsync(
        string coveRoot,
        int atCoveRoot,
        string agreed,
        AddDefaults runWide,
        IReadOnlyList<OfferedRootFolder> offered,
        IQueryable<VideoFile> inCoveRoot,
        CancellationToken ct)
    {
        string[] instanceRoots = [.. offered.Select(one => one.Path)];
        var holdingAll = PathText.MostSpecificRoot(agreed, instanceRoots);
        var inLibrary = instanceRoots
            .Select(rootFolder => PathText.TailBelow(rootFolder, agreed) is { } tail
                ? PathText.CandidateUnder(coveRoot, tail)
                : null)
            .ToArray();
        string[] foldersInside = [.. inLibrary.OfType<string>()];
        var under = new List<(string RootFolder, int Files)>();
        foreach (var (rootFolder, sameInLibrary) in instanceRoots.Zip(inLibrary))
        {
            if (rootFolder == holdingAll)
            {
                under.Add((rootFolder, atCoveRoot));
            }
            else if (sameInLibrary is { } folder)
            {
                under.Add((
                    rootFolder,
                    await inCoveRoot.CountAsync(StoredPath.IsUnder(folder, foldersInside), ct)
                        .ConfigureAwait(false)));
            }
        }

        string? most = null;
        var atMost = 0;
        foreach (var (rootFolder, held) in under)
        {
            // Root folders nest, and a file belongs to the deepest one that holds it.
            var deeper = under
                .Where(other => rootFolder == PathText.MostSpecificRoot(
                    other.RootFolder,
                    [.. under.Select(one => one.RootFolder)
                        .Where(one => PathText.TailBelow(other.RootFolder, one) is not null)]))
                .Sum(other => other.Files);

            // Strictly greater, so the first root folder of a tie keeps the choice.
            if (held - deeper > atMost)
            {
                most = rootFolder;
                atMost = held - deeper;
            }
        }

        if (most is not null)
        {
            return runWide with { RootFolderPath = most };
        }

        var inside = offered.Where(folder => under.Exists(one => one.RootFolder == folder.Path));

        return OfferedRootFolder.FirstAvailable(inside) is { } taken
            ? runWide with { RootFolderPath = taken }
            : new Refusal(MonitorRefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: agreed);
    }
}
