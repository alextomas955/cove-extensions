namespace Renamer.Contracts;

/// <summary>The JSON shape the <c>/undo</c> endpoint returns.</summary>
/// <remarks>
/// Each problem channel is a total paired with a sample of at most
/// <c>UndoRunAccumulator.MaxSampleEntries</c> entries, in the order the run hit them, because a batch
/// reaches library size and an entry per problem would be a payload proportional to the library.
/// <c>Undone</c> counts entries restored on disk and in the database and is never capped. A failed
/// entry moved back but threw on the database save, so its disk state rolled forward again. A skipped
/// entry found its original slot occupied or locked and was never clobbered. A warning entry was
/// restored but left a companion file behind. A call with no batch, an empty log, or a second undo
/// returns <c>Undone</c> zero with zero totals.
/// </remarks>
public sealed record UndoResult(
    int Undone,
    int FailedCount,
    IReadOnlyList<UndoEntryError> FailedSample,
    int SkippedCount,
    IReadOnlyList<UndoEntryError> SkippedSample,
    int WarningCount,
    IReadOnlyList<UndoEntryWarning> WarningSample);

/// <summary>One restored-but-incomplete entry surfaced in <see cref="UndoResult"/>.</summary>
/// <remarks>
/// There is no path pair, because the media file did return to its original path. Only a companion
/// did not, and <c>Detail</c> names which and why.
/// </remarks>
public sealed record UndoEntryWarning(int FileId, string Detail);

/// <summary>One failed or skipped reverse-replay entry surfaced in <see cref="UndoResult"/>.</summary>
/// <remarks>
/// <c>OldPath</c> is the original location the reverse move targeted and <c>NewPath</c> is the renamed
/// location the file currently sits at.
/// </remarks>
public sealed record UndoEntryError(int FileId, string OldPath, string NewPath, string Reason);

/// <summary>
/// The JSON shape the <c>/last-batch</c> endpoint returns: one rename's counts, when it happened,
/// and until when it can be undone.
/// </summary>
/// <remarks>
/// Counts only: never a path, never a kind, never a per-file collection, which is what lets the
/// endpoint keep its coarse any-renamer-read gate and keeps the response size independent of the
/// library. <c>Count</c> is what the batch journalled and is never decremented as files are restored;
/// <c>RemainingCount</c> is derived server-side, so remaining plus restored plus unrestorable equals
/// it. <c>ExpiresAtUtcTicks</c> is stated rather than derived by the reader, because a second copy of
/// the retention window would drift from the one the purge deletes rows by. It is measured from
/// <c>WrittenAtUtcTicks</c>, the earliest batch the operation opened: the purge keys on each batch's
/// own timestamp, so that is the moment after which the operation can no longer be restored whole.
/// With no batch, <c>HasBatch</c> is false and the other fields are zero or false.
/// </remarks>
public sealed record LastBatchSummary(
    bool HasBatch,
    int Count,
    int RemainingCount,
    int UnrestorableCount,
    long WrittenAtUtcTicks,
    long ExpiresAtUtcTicks,
    bool Consumed);
