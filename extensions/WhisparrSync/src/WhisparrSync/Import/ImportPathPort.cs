namespace WhisparrSync.Import;

/// <summary>What one candidate path is on disk.</summary>
/// <remarks>The size is null when there is no file to size.</remarks>
public sealed record ProbedPath(bool Exists, long? Size);

/// <summary>
/// The one seam through which this extension looks at the filesystem.
/// </summary>
/// <remarks>
/// Narrow on purpose: no method moves, renames, deletes, opens or writes, so no call site can
/// express one.
/// <para>
/// The path it takes is one <see cref="PathCandidateGuard"/> constructed or one the library holds.
/// Nothing here re-checks containment, so a caller handing it a reported string directly would be
/// probing the whole filesystem.
/// </para>
/// </remarks>
public interface IImportPathPort
{
    /// <summary>What is at <paramref name="path"/>, if anything.</summary>
    /// <remarks>
    /// Answers rather than throws when the path cannot be read: an unreadable path and an absent
    /// one are both no file this product can verify.
    /// </remarks>
    ProbedPath Probe(string path);
}

internal sealed class ImportPathPort : IImportPathPort
{
    public ProbedPath Probe(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new ProbedPath(true, file.Length) : new ProbedPath(false, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A path that cannot be read is not a file this product can verify, and the caller
            // acts the same way on either.
            return new ProbedPath(false, null);
        }
    }
}
