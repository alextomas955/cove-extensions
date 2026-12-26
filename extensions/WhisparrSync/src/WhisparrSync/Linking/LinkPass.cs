using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>One pass over scenes, with the root folders Whisparr had when it started.</summary>
internal sealed record LinkPass(
    LinkTarget Target, IReadOnlyList<OfferedRootFolder> InstanceRoots, LinkTally Tally)
{
    internal WhisparrTarget Whisparr => Target.Whisparr;
}
