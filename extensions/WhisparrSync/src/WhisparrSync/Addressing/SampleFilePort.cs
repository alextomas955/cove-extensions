using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Paths;

namespace WhisparrSync.Addressing;

/// <summary>
/// <c>Path</c> is spelled with forward slashes, as the library stores it. <c>IsOnDisk</c> is whether Cove
/// finds the file there at that size, which it does not where the file changed after the last scan.
/// </summary>
internal sealed record SampleFile(string Path, long Size, bool IsOnDisk);

/// <summary>
/// The one file a library root's path in Whisparr is worked out from. The database does the
/// narrowing, the ordering and the limit, because a library reaches millions of files.
/// </summary>
internal sealed class SampleFilePort(DbContext db)
{
    // How many files are looked at for one that is still on disk. The newest files are the likeliest to be,
    // and the bound keeps an unmounted library from being walked whole.
    internal const int FilesLookedAt = 100;

    /// <summary>
    /// Null where the root holds no video file. That root is not misconfigured: it has nothing to offer
    /// Whisparr.
    /// </summary>
    /// <param name="coveRoot">The library root.</param>
    /// <param name="inside">
    /// The folders in it that are root folders of Whisparr. It can have only these, so a file in them comes first.
    /// </param>
    /// <param name="coveRoots">Every library root.</param>
    /// <param name="ct">Stops the read.</param>
    public async Task<SampleFile?> ReadSampleFileAsync(
        string coveRoot, IReadOnlyList<string> inside, IReadOnlyList<string> coveRoots, CancellationToken ct)
    {
        foreach (var folder in inside)
        {
            if (await NewestAsync(folder, coveRoots, ct).ConfigureAwait(false) is { IsOnDisk: true } file)
            {
                return file;
            }
        }

        return await NewestAsync(coveRoot, coveRoots, ct).ConfigureAwait(false);
    }

    private async Task<SampleFile?> NewestAsync(
        string folder, IReadOnlyList<string> coveRoots, CancellationToken ct)
    {
        var newest = await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(StoredPath.IsUnder(folder, coveRoots))
            .OrderByDescending(file => file.Id)
            .Select(file => new { file.Path, file.Size })
            .Take(FilesLookedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // A file that changed since the last scan is not where the library says, so Whisparr cannot
        // have it either. Where none is on disk the newest is answered, because Whisparr may reach
        // files this machine cannot.
        var onDisk = newest.Find(file => FilePathPort.Probe(file.Path).Size == file.Size);
        return (onDisk ?? newest.FirstOrDefault()) is { } sample
            ? new SampleFile(sample.Path, sample.Size, onDisk is not null)
            : null;
    }
}
