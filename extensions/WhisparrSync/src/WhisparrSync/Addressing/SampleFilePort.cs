using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;

namespace WhisparrSync.Addressing;

/// <summary><c>Path</c> is spelled with forward slashes, as the library stores it.</summary>
internal sealed record SampleFile(string Path, long Size);

/// <summary>
/// The one file a library root's path in Whisparr is worked out from. The database does the
/// narrowing, the ordering and the limit, because a library reaches millions of files.
/// </summary>
// Narrowed on the path column, which Cove indexes.
internal sealed class SampleFilePort(DbContext db)
{
    // How many files are looked at for one that is still on disk. A deleted folder can hold the
    // first files of a root, and the bound keeps an unmounted library from being walked whole.
    internal const int FilesLookedAt = 100;

    /// <summary>
    /// Null where the root holds no video file and no link to one. That root is not misconfigured: it
    /// has nothing to offer Whisparr.
    /// </summary>
    public async Task<SampleFile?> ReadSampleFileAsync(
        string coveRoot, IReadOnlyList<string> coveRoots, CancellationToken ct)
    {
        var first = await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(StoredPath.IsUnder(coveRoot, coveRoots))
            .OrderBy(file => file.Path)
            .Select(file => new SampleFile(file.Path, file.Size))
            .Take(FilesLookedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // A file that changed since the last scan is not where the library says, so Whisparr cannot
        // have it either. Where none is on disk the first is answered, because Whisparr may reach
        // files this machine cannot.
        return first.FirstOrDefault(file => FilePathPort.Probe(file.Path).Size == file.Size)
            ?? first.FirstOrDefault()
            ?? FirstLinkUnder(coveRoot);
    }

    // The link to the last video of a root stays after the video is deleted, until a job that needs
    // the root's path in Whisparr removes it.
    private static SampleFile? FirstLinkUnder(string coveRoot)
        => TreePathGuard.TreeRootUnder(coveRoot) is { } treeRoot
            ? PathsIn(treeRoot, TreeLinkPort.FoldersIn(treeRoot))
                .SelectMany(folder => PathsIn(folder, TreeLinkPort.NamesIn(folder)))
                .Where(path => TreeLinkPort.Identify(path) is { } file
                    && TreePathGuard.IsComposedName(Path.GetFileName(path), file.Identity))
                .Select(path => FilePathPort.Probe(path).Size is { } size ? new SampleFile(path, size) : null)
                .FirstOrDefault(link => link is not null)
            : null;

    private static IEnumerable<string> PathsIn(string folder, IEnumerable<string> names)
        => names.Select(name => PathText.CandidateUnder(folder, name)).OfType<string>();
}
