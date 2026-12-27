namespace WhisparrSync.Paths;

internal sealed record ProbedPath(bool Exists, long? Size);

/// <summary>
/// Checks no containment, so the path must be one <see cref="PathCandidateGuard"/>
/// built or one the library holds. A reported path passed here directly would probe the whole file
/// system.
/// </summary>
internal static class FilePathPort
{
    public static ProbedPath Probe(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new ProbedPath(true, file.Length) : new ProbedPath(false, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // A path that cannot be read answers as an absent one.
            return new ProbedPath(false, null);
        }
    }
}
