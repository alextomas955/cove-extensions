using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Contracts;

public sealed record ScanStatusCount(RenamerStatus Status, int Count);

public sealed record ScanKindSummary(RenamerFileKind Kind, IReadOnlyList<ScanStatusCount> StatusCounts);

/// <summary>The unsaved settings to scan with. Null uses the saved ones.</summary>
public sealed record ScanLibraryRequest(RenamerOptions? Options);

/// <summary><c>RunId</c> is what <c>/last-scan/{runId}</c> takes.</summary>
public sealed record ScanEnqueued(string JobId, string RunId);

internal interface IRunSummary
{
    int SchemaVersion { get; }
    string RunId { get; }
    string? OwnerKey { get; }
}

/// <summary>What is stored about the latest library scan.</summary>
/// <remarks>
/// The counts cover only what the caller named by <c>OwnerKey</c> could read, so only that caller may read
/// them. A null owner is one identity, for callers Cove gives no owner, and does not mean "anyone".
/// </remarks>
public sealed record ScanSummary(
    int SchemaVersion,
    string RunId,
    string? OwnerKey,
    IReadOnlyList<ScanKindSummary> Kinds) : IRunSummary
{
    // Raise this when the shape changes. An older stored value then reads as no scan.
    public const int CurrentSchemaVersion = 3;
}

/// <summary>The latest scan, summed over the kinds the caller may read.</summary>
public sealed record ScanSummaryView(int TotalFiles, int WillChange, int Attention, int NoChange)
{
    public static ScanSummaryView From(ScanSummary summary, IReadOnlyList<RenamerFileKind> readableKinds)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(readableKinds);

        var byBucket = summary.Kinds
            .Where(k => readableKinds.Contains(k.Kind))
            .SelectMany(k => k.StatusCounts)
            .ToLookup(c => ScanBucket.Of(c.Status), c => c.Count);

        return new ScanSummaryView(
            TotalFiles: byBucket.Sum(counts => counts.Sum()),
            WillChange: byBucket[ScanBucketKind.WillChange].Sum(),
            Attention: byBucket[ScanBucketKind.Attention].Sum(),
            NoChange: byBucket[ScanBucketKind.NoChange].Sum());
    }
}

/// <summary>One file of a library dry run, planned when the page is read.</summary>
/// <remarks>
/// Paths use forward slashes. <c>NewFullPath</c> is the old path for a skip or a no-op, and <c>Reason</c> is
/// null for a rename or a move. <c>InFlightPathOverflow</c> means the copy to another drive needs a temporary
/// name that is too long, so the move will fail although the new path fits.
/// </remarks>
public sealed record ScanRow(
    RenamerFileKind Kind,
    int EntityId,
    int FileId,
    string OldFullPath,
    string NewFullPath,
    RenamerStatus Status,
    ScanBucketKind Bucket,
    string? Reason,
    bool Suffixed,
    bool Sanitized,
    bool InFlightPathOverflow)
{
    public static ScanRow From(
        RenamerFileKind kind, int entityId, RenamerPlanItem item, bool inFlightPathOverflow)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new ScanRow(
            kind,
            entityId,
            item.FileId,
            item.OldFullPath,
            item.NewFullPath,
            item.Status,
            ScanBucket.Of(item.Status),
            item.Reason,
            item.Suffixed,
            item.Sanitized,
            inFlightPathOverflow);
    }
}

/// <summary>The last item read. The next page starts after it.</summary>
public sealed record ScanCursor(RenamerFileKind Kind, int AfterEntityId);

/// <remarks>
/// <c>Next</c> is null at the end of the library. With <c>BudgetExhausted</c> the request stopped before the
/// page was full, because it had looked at as many items as one request may.
/// </remarks>
public sealed record ScanRowsPage(
    IReadOnlyList<ScanRow> Rows,
    ScanCursor? Next,
    int EntitiesExamined,
    bool BudgetExhausted);

/// <remarks>
/// Every member is optional. Without <c>Options</c> the saved settings are used, and without <c>Kind</c> and
/// <c>AfterEntityId</c> the walk starts at the beginning. <c>Query</c> matches a part of a path, ignoring case.
/// </remarks>
public sealed record ScanRowsRequest(
    RenamerOptions? Options,
    RenamerFileKind? Kind,
    int? AfterEntityId,
    int? Take,
    string? Query,
    ScanBucketKind? Bucket);
