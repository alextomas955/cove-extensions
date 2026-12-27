using System.Linq.Expressions;
using Cove.Core.Entities;

namespace WhisparrSync.Paths;

/// <summary>The spelling of a path that the database compares where letter case does not count.</summary>
/// <remarks>
/// The database's own upper(), which Cove indexes the paths of its files by. It can leave letters outside
/// ASCII as they are, where .NET changes them, so a query folds both of the paths it compares with this.
/// </remarks>
internal static class StoredPath
{
    internal static string Upper(string path)
        => throw new InvalidOperationException("Only a database query can use this.");

    /// <summary>Whether a file is under <paramref name="folder"/>, one of <paramref name="folders"/>.</summary>
    /// <remarks>
    /// A person types a folder into the settings of Cove or of Whisparr, and the library reads its files off
    /// the disk, so the two can differ in case. Where another of the folders differs from this one only in
    /// case, they are two folders, each with its own files.
    /// </remarks>
    internal static Expression<Func<VideoFile, bool>> IsUnder(string folder, IReadOnlyList<string> folders)
    {
        // Stored paths are the forward-slash form. The separator at the end keeps out a folder whose name
        // only begins with this one's.
        var prefix = PathText.PrefixOf(folder);

        return folders.Any(other => PathText.PrefixOf(other) is var also
                && also != prefix
                && string.Equals(also, prefix, StringComparison.OrdinalIgnoreCase))
            ? file => file.Path.StartsWith(prefix)
            : file => Upper(file.Path).StartsWith(Upper(prefix));
    }
}
