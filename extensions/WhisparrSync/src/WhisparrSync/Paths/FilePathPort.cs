namespace WhisparrSync.Paths;

internal sealed record ProbedPath(bool Exists, long? Size);

/// <summary>
/// Checks no containment, so the path must be one <see cref="PathCandidateGuard"/>
/// built or one the library holds. A reported path passed here directly would probe the whole file
/// system.
/// </summary>
internal static class FilePathPort
{
    /// <summary>
    /// Null where that cannot be read: a folder on the way may not be opened, or the drive does not
    /// answer.
    /// </summary>
    public static bool? IsThere(string path)
    {
        try
        {
            File.GetAttributes(path);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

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
