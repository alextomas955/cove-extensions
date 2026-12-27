using Cove.Core.Interfaces;

namespace WhisparrSync.Paths;

internal sealed class LibraryRoots(CoveConfiguration config)
{
    /// <summary>
    /// Read on each call, because the user can change the paths. Blank ones are left out.
    /// </summary>
    public IReadOnlyList<string> Read()
        => [.. config.CovePaths
            .Select(path => path.Path)
            .Where(path => !string.IsNullOrWhiteSpace(path))];
}
