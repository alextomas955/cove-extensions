namespace Renamer.Contracts;

/// <summary>The ids in destination rules that no studio or tag in Cove has any more.</summary>
public sealed record OrphanedRulesView(
    IReadOnlyList<int> Studios,
    IReadOnlyList<int> Tags);

/// <summary>Cove's library paths, absolute with forward slashes, in configuration order.</summary>
public sealed record LibraryPathsView(IReadOnlyList<string> Paths);
