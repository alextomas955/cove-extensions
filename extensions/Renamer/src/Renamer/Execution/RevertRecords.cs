namespace Renamer.Execution;

/// <summary>One renamed file, as an undo needs it.</summary>
/// <remarks>
/// <c>EntityId</c> is the video, image, audio or text and <c>FileId</c> its file. <c>OldPath</c> uses
/// forward slashes. <c>SidecarsJson</c> holds a serialized <see cref="RevertDelta"/>, which is not JSON.
/// </remarks>
public sealed record RevertRow(
    string RunId,
    long Seq,
    int EntityId,
    int FileId,
    string OldPath,
    string SidecarsJson);

/// <summary>One page of a batch, newest first.</summary>
public sealed record RevertBatch(string RunId, RenamerFileKind Kind, IReadOnlyList<RevertRow> Rows);

/// <summary>One user action, summed over its batches.</summary>
/// <remarks>
/// <c>OpenedAtUtcTicks</c> is from the earliest batch, which is when the user clicked. Batches expire one
/// by one, so an operation at the edge of the retention window can lose its first ones.
/// </remarks>
public readonly record struct RevertOperationSummary(
    string OperationId,
    long OpenedAtUtcTicks,
    int OriginalCount,
    int RestoredCount,
    int UnrestorableCount)
{
    public int Remaining => OriginalCount - RestoredCount - UnrestorableCount;
}

/// <remarks>
/// <c>WrittenAtUtcTicks</c> and <c>RunId</c> are the cursor for the next batch. Never send <c>Kind</c> to
/// a caller: it would tell someone who may read one kind that another one was renamed.
/// </remarks>
public readonly record struct RevertBatchSummary(string RunId, RenamerFileKind Kind, long WrittenAtUtcTicks);
