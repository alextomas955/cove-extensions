namespace Renamer.Execution;

/// <summary>One journalled file move, replayed backwards to restore the file.</summary>
/// <remarks>
/// <c>EntityId</c> is the parent entity the forward rename published its event for, not
/// <c>FileId</c>, the renamed physical file row. <c>OldPath</c> is forward-slash form.
/// <c>SidecarsJson</c> holds the serialized <see cref="RevertDelta"/>.
/// </remarks>
public sealed record RevertRow(
    string RunId,
    long Seq,
    int EntityId,
    int FileId,
    string OldPath,
    string SidecarsJson);

/// <summary>A batch with rows to restore.</summary>
/// <remarks>
/// <c>Kind</c> is single per run, so it lives on the batch and never on a row. <c>Rows</c> is one
/// page, newest-first, which is why a replay over this record covers only part of a run.
/// </remarks>
public sealed record RevertBatch(string RunId, RenamerFileKind Kind, IReadOnlyList<RevertRow> Rows);

/// <summary>One user action's aggregate, summed over every batch it opened.</summary>
/// <remarks>
/// <c>OpenedAtUtcTicks</c> is the earliest of its batches' open timestamps, so it is the moment the
/// user clicked. The purge still measures retention from each batch's own timestamp, so a run
/// spanning the cutoff loses its earliest batches and a later undo restores only part of it.
/// </remarks>
public readonly record struct RevertOperationSummary(
    string OperationId,
    long OpenedAtUtcTicks,
    int OriginalCount,
    int RestoredCount,
    int UnrestorableCount)
{
    /// <summary>How many files the operation still has to restore.</summary>
    /// <remarks>Derived, never stored: three numbers that must sum correctly can disagree.</remarks>
    public int Remaining => OriginalCount - RestoredCount - UnrestorableCount;
}

/// <summary>One batch of an operation, as the undo loop walks them.</summary>
/// <remarks>
/// <c>WrittenAtUtcTicks</c> and <c>RunId</c> are the walk's cursor. <c>Kind</c> never reaches the wire,
/// because it would tell a caller holding one kind's read permission which kind was renamed.
/// </remarks>
public readonly record struct RevertBatchSummary(string RunId, RenamerFileKind Kind, long WrittenAtUtcTicks);
