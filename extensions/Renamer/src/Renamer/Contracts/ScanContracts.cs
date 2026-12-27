using Renamer.Planner;

namespace Renamer.Contracts;

/// <summary>How many files of a completed scan landed on one <see cref="RenamerStatus"/>.</summary>
/// <remarks>The count is exact, never sampled or estimated.</remarks>
public sealed record ScanStatusCount(RenamerStatus Status, int Count);

/// <summary>One kind's slice of a completed whole-library scan.</summary>
/// <remarks>
/// The counts stay split per kind so the readback can drop the kinds the caller may no longer see.
/// <c>StatusCounts</c> lists every <see cref="RenamerStatus"/> in declaration order.
/// </remarks>
public sealed record ScanKindSummary(RenamerFileKind Kind, IReadOnlyList<ScanStatusCount> StatusCounts);

/// <summary>
/// Optional body for the whole-library <c>/scan-library</c> dry-run enqueue, carrying the caller's
/// current and possibly unsaved options.
/// </summary>
/// <remarks>
/// The options travel as a JSON string in the stored blob's spelling, parsed and repaired the way a
/// saved load is, so a dry run on unsaved edits reads them exactly as a rename would. Null or blank
/// means scan with the saved options.
/// </remarks>
public sealed record ScanLibraryRequest(string? Options);

/// <summary>What <c>POST /scan-library</c> returns: the job to poll and the run to read back.</summary>
/// <remarks>
/// <c>RunId</c> is what <c>/last-scan/{runId}</c> takes, so a caller reads its own scan's figures and
/// never those of a scan that completed after it.
/// </remarks>
public sealed record ScanEnqueued(string JobId, string RunId);

/// <summary>What the readback of a stored whole-library run checks before it serves the run.</summary>
internal interface IRunSummary
{
    int SchemaVersion { get; }
    string RunId { get; }
    string? OwnerKey { get; }
}

/// <summary>What a completed whole-library scan persists: per-kind file counts by status.</summary>
/// <remarks>
/// Nothing per file is stored. The value's size is a function of the kind count and the
/// <see cref="RenamerStatus"/> member count, never of the library size. <c>Kinds</c> holds one entry
/// per kind that had at least one entity. One value is kept, the latest scan's; <c>RunId</c> says
/// which scan that is, and <c>OwnerKey</c> which caller ran it. The figures cover only the entities
/// that caller could read, so the readback serves them to that caller alone; null is the key of a
/// principal the host gives no owner, which is one identity, not "anyone".
/// </remarks>
public sealed record ScanSummary(
    int SchemaVersion,
    string RunId,
    string? OwnerKey,
    IReadOnlyList<ScanKindSummary> Kinds) : IRunSummary
{
    // The readback compares this stamp and 404s on a value it does not recognise, so a later reshape
    // of the record degrades to "no scan yet" instead of throwing on an old stored value.
    public const int CurrentSchemaVersion = 3;
}

/// <summary>
/// What <c>/last-scan/{runId}</c> returns: the stored <see cref="ScanSummary"/> summed over the kinds
/// the calling principal may read.
/// </summary>
/// <remarks><c>StatusCounts</c> is in <see cref="RenamerStatus"/> declaration order.</remarks>
public sealed record ScanSummaryView(int TotalFiles, IReadOnlyList<ScanStatusCount> StatusCounts)
{
    /// <summary>Sums <paramref name="summary"/> over <paramref name="readableKinds"/>.</summary>
    public static ScanSummaryView From(ScanSummary summary, IReadOnlyList<RenamerFileKind> readableKinds)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(readableKinds);

        var byStatus = summary.Kinds
            .Where(k => readableKinds.Contains(k.Kind))
            .SelectMany(k => k.StatusCounts)
            .ToLookup(c => c.Status, c => c.Count);

        return new ScanSummaryView(
            TotalFiles: byStatus.Sum(counts => counts.Sum()),
            StatusCounts: [.. Enum.GetValues<RenamerStatus>()
                .Select(status => new ScanStatusCount(status, byStatus[status].Sum()))]);
    }
}

/// <summary>
/// One planned file of a whole-library dry run, served by <c>/scan-rows</c> a page at a time.
/// </summary>
/// <remarks>
/// The row is never persisted: it is planned on demand for the page being read. Paths are
/// forward-slash, and <c>NewFullPath</c> repeats the old path for a no-op or skip. <c>Reason</c> is
/// null for a plain rename or move. <c>InFlightPathOverflow</c> says the cross-volume copy would
/// overrun the path budget while in flight; see <see cref="BatchPreview.InFlightPathOverflows"/>.
/// </remarks>
public sealed record ScanRow(
    RenamerFileKind Kind,
    int EntityId,
    int FileId,
    string OldFullPath,
    string NewFullPath,
    RenamerStatus Status,
    string? Reason,
    bool Suffixed,
    bool Sanitized,
    bool InFlightPathOverflow)
{
    /// <summary>Projects a planned item onto its wire shape.</summary>
    /// <remarks>
    /// <paramref name="inFlightPathOverflow"/> is handed in because the caller holds the options, so
    /// the budget this row is measured against is the one the planner used.
    /// </remarks>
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
            item.Reason,
            item.Suffixed,
            item.Sanitized,
            inFlightPathOverflow);
    }
}

/// <summary>
/// Where a <c>/scan-rows</c> walk resumes: the kind being walked and the last entity id it consumed.
/// </summary>
/// <remarks>
/// An entity's files are planned together, so the cursor addresses entities, never rows. The next
/// page starts strictly after <c>AfterEntityId</c>.
/// </remarks>
public sealed record ScanCursor(RenamerFileKind Kind, int AfterEntityId);

/// <summary>One page of a whole-library dry run.</summary>
/// <remarks>
/// <c>Next</c> is null once the walk has observed the end of the last readable kind; a non-null
/// cursor means there may be more, which the following request settles. <c>EntitiesExamined</c>
/// counts entities planned to fill this page, whether or not their rows survived the filters, and
/// <c>BudgetExhausted</c> says the request hit its per-request entity budget before filling the page.
/// </remarks>
public sealed record ScanRowsPage(
    IReadOnlyList<ScanRow> Rows,
    ScanCursor? Next,
    int EntitiesExamined,
    bool BudgetExhausted);

/// <summary>
/// The <c>/scan-rows</c> request body: where to resume, how much to take, and how to filter.
/// </summary>
/// <remarks>
/// <c>Options</c> travels as a JSON string, as it does on <c>/scan-library</c>, and null plans with
/// the saved options. <c>Kind</c> null starts at the first readable kind,
/// <c>AfterEntityId</c> null starts at the beginning of the kind, a non-positive <c>Take</c>
/// falls back to the pager default and is otherwise clamped to its maximum, <c>Query</c> is a
/// case-insensitive path substring, and <c>Bucket</c> takes a <see cref="ScanBucketKind"/> name or
/// <c>all</c>.
/// </remarks>
public sealed record ScanRowsRequest(
    string? Options,
    string? Kind,
    int? AfterEntityId,
    int? Take,
    string? Query,
    string? Bucket);
