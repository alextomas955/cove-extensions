namespace Renamer.Contracts;

/// <remarks>
/// The counts are complete. Each sample holds only the first entries, so that the answer does not grow with
/// the library. A failed file is at its new path again, because its save failed. A skipped file was not
/// moved. A warning is for a file that came back without one that belongs to it, such as a caption.
/// </remarks>
public sealed record UndoResult(
    int Undone,
    int FailedCount,
    IReadOnlyList<UndoEntryError> FailedSample,
    int SkippedCount,
    IReadOnlyList<UndoEntryError> SkippedSample,
    int WarningCount,
    IReadOnlyList<UndoEntryWarning> WarningSample);

/// <summary>The file came back. <c>Detail</c> names what did not come back with it, and why.</summary>
public sealed record UndoEntryWarning(int FileId, string Detail);

/// <summary>
/// <c>OldPath</c> is where the file should go back to, and <c>NewPath</c> is where it is now.
/// </summary>
public sealed record UndoEntryError(int FileId, string OldPath, string NewPath, string Reason);

/// <summary>The rename that an undo would reverse.</summary>
/// <remarks>
/// Holds no path and no kind, because an account that may read only one kind can call this. <c>Count</c>
/// stays the same while files are restored. <c>ExpiresAtUtcTicks</c> counts from the first batch, because
/// from then on the rename cannot be undone completely.
/// </remarks>
public sealed record LastBatchSummary(
    bool HasBatch,
    int Count,
    int RemainingCount,
    int UnrestorableCount,
    long WrittenAtUtcTicks,
    long ExpiresAtUtcTicks,
    bool Consumed);
