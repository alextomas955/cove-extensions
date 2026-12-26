namespace WhisparrSync.Import;

/// <summary>One file row, where the library keeps its file, and when Cove first added it.</summary>
/// <remarks>
/// A rename or a move inside Cove keeps the row, so it keeps the instant and the size too. While a
/// move runs, the file can be at neither the old path nor the new one.
/// </remarks>
internal sealed record HeldName(int FileId, string Path, DateTimeOffset AddedAtUtc, long Size);
