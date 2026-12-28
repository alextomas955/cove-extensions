namespace Renamer.Contracts;

/// <summary>The file counts of one kind.</summary>
/// <remarks>
/// A file that already had its right name is in none of the counts. <c>StoppedForSpace</c> means the kind
/// stopped early because a drive was full, so the counts cover only what ran before that.
/// </remarks>
public sealed record LibraryRenameKindTally(
    RenamerFileKind Kind,
    int Renamed,
    int Skipped,
    int Failed,
    bool StoppedForSpace);

/// <summary>What is stored about the latest library rename.</summary>
/// <remarks>
/// The counts cover only what the caller named by <c>OwnerKey</c> could write, so only that caller may read
/// them. A null owner is one identity, for callers Cove gives no owner, and does not mean "anyone".
/// </remarks>
public sealed record LibraryRenameSummary(
    int SchemaVersion,
    string RunId,
    string? OwnerKey,
    long CompletedAtUtcTicks,
    IReadOnlyList<LibraryRenameKindTally> Kinds) : IRunSummary
{
    // Raise this when the shape changes. An older stored value then reads as no run.
    public const int CurrentSchemaVersion = 3;
}

/// <summary><c>RunId</c> is what <c>/last-library-rename/{runId}</c> takes.</summary>
public sealed record LibraryRenameEnqueued(string JobId, string RunId);

/// <summary>The latest library rename, summed over the kinds the caller may read.</summary>
/// <remarks><c>Kinds</c> names those kinds, and <c>StoppedForSpace</c> the ones that ran out of space.</remarks>
public sealed record LibraryRenameSummaryView(
    int Renamed,
    int Skipped,
    int Failed,
    IReadOnlyList<RenamerFileKind> StoppedForSpace,
    long CompletedAtUtcTicks,
    IReadOnlyList<RenamerFileKind> Kinds)
{
    public static LibraryRenameSummaryView From(
        LibraryRenameSummary summary, IReadOnlyList<RenamerFileKind> readableKinds)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(readableKinds);

        var kinds = summary.Kinds.Where(k => readableKinds.Contains(k.Kind)).ToList();
        return new LibraryRenameSummaryView(
            Renamed: kinds.Sum(k => k.Renamed),
            Skipped: kinds.Sum(k => k.Skipped),
            Failed: kinds.Sum(k => k.Failed),
            StoppedForSpace: [.. kinds.Where(k => k.StoppedForSpace).Select(k => k.Kind)],
            CompletedAtUtcTicks: summary.CompletedAtUtcTicks,
            Kinds: [.. kinds.Select(k => k.Kind)]);
    }
}
