using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

internal static class ReachingRoot
{
    /// <summary>
    /// The root folder a file under <paramref name="instanceFolder"/> can be linked into: the one
    /// that shares the longest leading path with it. Null where none shares anything, because
    /// Whisparr would copy the file there.
    /// </summary>
    /// <remarks>
    /// A hard link cannot cross a file system. Where Whisparr reaches several of the library's
    /// volumes, each is mounted under its own leading segment. Of several roots that share the same
    /// length, the one holding the folder is taken, then the first one Whisparr can reach.
    /// </remarks>
    internal static string? From(
        string instanceFolder, IReadOnlyList<OfferedRootFolder> instanceRoots)
    {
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
