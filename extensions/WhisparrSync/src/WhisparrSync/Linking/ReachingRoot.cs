using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

internal static class ReachingRoot
{
    /// <summary>
    /// The declared root a file under <paramref name="instanceFolder"/> can be linked into.
    /// </summary>
    /// <remarks>
    /// The root sharing the longest leading path with the folder. A hard link cannot cross a
    /// filesystem, and on an instance reaching several of the library's volumes each is mounted
    /// under its own leading segment, so the root sharing that segment is the one on the same
    /// filesystem. A root sharing nothing answers null, and a caller registers nothing there rather
    /// than registering where a link would copy the file instead.
    /// <para>
    /// Of several roots that share the same length, the one holding the folder is taken, then the
    /// first one the instance can reach.
    /// </para>
    /// </remarks>
    internal static string? From(
        string instanceFolder, IReadOnlyList<OfferedRootFolder> instanceRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceFolder);
        ArgumentNullException.ThrowIfNull(instanceRoots);

        List<OfferedRootFolder> nearest = [];
        var shared = 1;
        foreach (var root in instanceRoots)
        {
            var common = SharedSegments(instanceFolder, root.Path);
            if (common > shared)
            {
                shared = common;
                nearest.Clear();
            }

            if (common == shared)
            {
                nearest.Add(root);
            }
        }

        return PathText.MostSpecificRoot(instanceFolder, [.. nearest.Select(root => root.Path)])
            ?? OfferedRootFolder.FirstAvailable(nearest);
    }

    // Leading path segments the two have in common, compared the way the instance spells its own
    // filesystem.
    private static int SharedSegments(string folder, string root)
    {
        var left = PathText.Normalize(folder)
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        var right = PathText.Normalize(root)
            .Split('/', StringSplitOptions.RemoveEmptyEntries);

        var shared = 0;
        while (shared < left.Length
            && shared < right.Length
            && string.Equals(left[shared], right[shared], StringComparison.OrdinalIgnoreCase))
        {
            shared++;
        }

        return shared;
    }
}
