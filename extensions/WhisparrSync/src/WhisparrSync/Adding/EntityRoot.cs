using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>The root folder that an add names, chosen from the files of what is being
/// added.</summary>
/// <remarks>
/// An entity added where none of its files are is an entry in Whisparr that can never link
/// anything. An entity with no file keeps the run-wide root.
/// <para>
/// Whisparr refuses a path that is not exactly one of its root folders, and a library root need not
/// be one: a root folder can be inside it, or hold it. So the add names the root folder that holds
/// the files. Where none does, it names the first available one inside the library root, or the
/// first one inside it.
/// </para>
/// </remarks>
internal sealed class EntityRoot(FolderAddressPort addressing, LibraryRoots libraryRoots)
{
    // The root holding most of the entity's files. A tie takes the root Cove's configured order
    // names first, so two runs choose the same one.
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
                RefusalKind.NoAgreedRootForThisEntity,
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

    // Files can be in the library root and in none of its root folders: a download for a scene with
    // no file is placed at the top of the library root.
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
            : new Refusal(RefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: agreed);
    }
}
