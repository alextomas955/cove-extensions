namespace Renamer.Planner;

// Whether a move stays on one volume. One that does not is copied and verified, and counts for the
// free-space check and the preview's warning.
//
// A volume is the path root on Windows and the mount point on Unix, where Path.GetPathRoot is "/" for
// every path. Keyed on that, a move between two mounts would skip those checks.
public static class VolumeClassifier
{
    private const string UnixRoot = "/";

    // Read once per process. A path under a mount that appears later counts as its enclosing mount.
    private static readonly Lazy<IReadOnlyCollection<string>> RealMountPoints = new(ReadMountPoints);

    // Not PathOps.PathsEqual, which also ignores case on macOS: two mount points that differ only by case are
    // two volumes, and treating them as one would skip the verified copy.
    public static bool SameVolume(string pathA, string pathB, IReadOnlyCollection<string>? mountPoints = null)
    {
        var cmp = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return string.Equals(VolumeKey(pathA, mountPoints), VolumeKey(pathB, mountPoints), cmp);
    }

    // Empty for a relative path.
    public static string VolumeKey(string path, IReadOnlyCollection<string>? mountPoints = null)
    {
        string root = Path.GetPathRoot(path) ?? string.Empty;

        if (OperatingSystem.IsWindows() || root.Length == 0)
        {
            return root;
        }

        string best = UnixRoot;
        foreach (string mount in mountPoints ?? RealMountPoints.Value)
        {
            string candidate = Normalize(mount);
            if (candidate.Length <= best.Length || !Encloses(candidate, path))
            {
                continue;
            }

            best = candidate;
        }

        return best;
    }

    private static string Normalize(string mount)
        => mount.Length > 1 ? mount.TrimEnd('/') : mount;

    // "/mnt/media2" is not under "/mnt/media".
    private static bool Encloses(string mount, string path)
        => path.Equals(mount, StringComparison.Ordinal)
            || path.StartsWith(mount + UnixRoot, StringComparison.Ordinal);

    private static IReadOnlyCollection<string> ReadMountPoints()
    {
        try
        {
            return [.. DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Everything then counts as one volume.
            return [UnixRoot];
        }
    }
}
