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
/// <para>A root answers the same file every time, so a run's probes are repeatable.</para>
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
internal sealed class SampleFilePort(DbContext db) : ISampleFilePort
{
    public async Task<SampleFile?> ReadSampleFileAsync(string coveRoot, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);

        // The stored path is the forward-slash form, so a root configured with the other separator
        // would otherwise match nothing.
        var prefix = PathCandidateGuard.PrefixOf(coveRoot);

        return await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.Path.StartsWith(prefix))
            .OrderBy(file => file.Path)
            .Select(file => new SampleFile(file.Path, file.Size))
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }
}
