using Cove.Core.Interfaces;

namespace WhisparrSync.Paths;

/// <summary>Cove's library paths, as its settings spell them.</summary>
internal sealed class LibraryRoots(CoveConfiguration config)
{
    /// <summary>The paths as they are configured now, with the blank ones left out.</summary>
    public IReadOnlyList<string> Read()
        => [.. config.CovePaths
            .Select(path => path.Path)
            .Where(path => !string.IsNullOrWhiteSpace(path))];
}
