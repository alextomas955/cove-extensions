using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Import;

namespace WhisparrSync.Addressing;

/// <summary>One file the library holds, and its length in bytes.</summary>
/// <remarks>Path is the forward-slash spelling the library stores.</remarks>
public sealed record SampleFile(string Path, long Size);

/// <summary>Supplies the one file a library root establishes its agreement from.</summary>
/// <remarks>
/// One row per root, whatever that root holds. Libraries reach millions of files, so the narrowing,
/// the ordering and the limit belong to the database and no implementation may collect.
/// <para>
/// A root answers the same file while the files on disk stay as they are, so a run's probes are
/// repeatable.
/// </para>
/// </remarks>
public interface ISampleFilePort
{
    /// <summary>One file under <paramref name="coveRoot"/>, or null where the root holds none.</summary>
    /// <remarks>
    /// A root holding no video file is not a misconfigured root. It has nothing to establish an
    /// agreement from and nothing to offer an instance either, so the absence is an answer.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="coveRoot"/> is blank.</exception>
    Task<SampleFile?> ReadSampleFileAsync(string coveRoot, CancellationToken ct);
}

// Binds the base DbContext: this extension compiles against the host's entity assembly but not
// against the assembly its context lives in, and the host registers that context as the base type.
// The narrowing is on the denormalized path column the host indexes, so the database answers the
// prefix from that index.
internal sealed class SampleFilePort(DbContext db, IImportPathPort disk) : ISampleFilePort
{
    // How many files are looked at for one that is still on disk. A deleted folder can hold the
    // first files of a root, and the bound keeps an unmounted library from being walked whole.
    internal const int FilesLookedAt = 100;

    public async Task<SampleFile?> ReadSampleFileAsync(string coveRoot, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);

        // The stored path is the forward-slash form, so a root configured with the other separator
        // would otherwise match nothing.
        var prefix = PathCandidateGuard.PrefixOf(coveRoot);

        var first = await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.Path.StartsWith(prefix))
            .OrderBy(file => file.Path)
            .Select(file => new SampleFile(file.Path, file.Size))
            .Take(FilesLookedAt)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // A file deleted, moved or replaced since the last scan is not where the library says at
        // the size it says, so the instance cannot have it either. Where none is on disk the first
        // is answered, because the instance may still reach files this machine cannot.
        return first.FirstOrDefault(file => disk.Probe(file.Path).Size == file.Size)
            ?? first.FirstOrDefault();
    }
}
