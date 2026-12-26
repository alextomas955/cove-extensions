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
}
