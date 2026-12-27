using System.Linq.Expressions;
using Cove.Core.Entities;

namespace WhisparrSync.Paths;

/// <summary>
/// The database's own upper(), which Cove indexes the paths of its files by. It can leave letters
/// outside ASCII as they are, where .NET changes them, so a query folds both of the paths it
/// compares with this.
/// </summary>
internal static class StoredPath
{
    internal static string Upper(string path)
        => throw new InvalidOperationException("Only a database query can use this.");

    /// <summary>
    /// The user types a folder and the library reads its files off the disk, so the two can differ
    /// in case. Where another of <paramref name="folders"/> differs from this one only in case,
    /// they are two folders, and case then counts.
    /// </summary>
    internal static Expression<Func<VideoFile, bool>> IsUnder(string folder, IReadOnlyList<string> folders)
    {
        var prefix = PathText.PrefixOf(folder);

        return folders.Any(other => PathText.PrefixOf(other) is var also
                && also != prefix
                && string.Equals(also, prefix, StringComparison.OrdinalIgnoreCase))
            ? file => file.Path.StartsWith(prefix)
            : file => Upper(file.Path).StartsWith(Upper(prefix));
    }
}
