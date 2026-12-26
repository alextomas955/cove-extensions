namespace WhisparrSync.Import;

/// <summary>What one call to the host's own import produced.</summary>
/// <remarks>
/// <c>FileId</c> is the row the call attached to the item, and <c>HeldBefore</c> is the rows the item
/// held before the call. The host announces the import before the call returns, so another extension
/// can have renamed the new file already. A row's key does not change then, and its path does.
/// </remarks>
internal sealed record LibraryImport(int VideoId)
{
    public int? FileId { get; init; }

    public IReadOnlyList<int> HeldBefore { get; init; } = [];
}
