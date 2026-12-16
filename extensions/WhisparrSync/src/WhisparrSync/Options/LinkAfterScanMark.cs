namespace WhisparrSync.Options;

/// <summary>The last file Cove added that the job linking new files has passed.</summary>
/// <remarks>
/// A file comes after the mark when Cove added it later, or at the same instant with a higher file
/// id. Several files can share one instant, so the instant alone would leave out a file that shares
/// it with the last one a page reached.
/// </remarks>
public sealed record LinkAfterScanMark(DateTimeOffset AddedAtUtc, int FileId);
