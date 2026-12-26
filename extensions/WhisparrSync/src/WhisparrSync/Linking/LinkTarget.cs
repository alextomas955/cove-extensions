using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>The Whisparr one job links files for, and Cove's library paths.</summary>
/// <remarks><c>Source</c> is the metadata source that Whisparr knows scenes by.</remarks>
internal sealed record LinkTarget(
    WhisparrTarget Whisparr, MetadataSource Source, IReadOnlyList<string> CoveRoots)
{
    // One for the job, because it remembers which library paths have the file that keeps Cove's scan out.
    internal TreeReconcileStep Folders { get; } = new();
}
