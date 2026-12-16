namespace WhisparrSync.Options;

/// <summary>The last file Cove added that the job linking new files has passed.</summary>
/// <remarks>
/// A file comes after the mark when Cove added it later, or at the same instant with a higher file
/// id. Several files can share one instant, so the instant alone would leave out a file that shares
/// it with the last one a page reached.
/// </remarks>
public sealed record LinkAfterScanMark
{
    public DateTimeOffset AddedAtUtc { get; init; }

    public int FileId { get; init; }

    /// <summary>
    /// The runs in a row that stopped at the first file after the mark because Whisparr's answer
    /// about its scene could not be read. Any move of the mark resets it.
    /// </summary>
    public int FailedRuns { get; init; }

    /// <summary>
    /// The last of Cove's video identifier rows the job has read, null before its first run.
    /// </summary>
    /// <remarks>
    /// Cove numbers these rows in the order it adds them, so a row after this one is an identifier
    /// set later. Through it the job reaches a file it passed while its scene had no identifier.
    /// </remarks>
    public int? IdentifiedAfterRow { get; init; }

    /// <summary>
    /// When the setting was turned on, stored together with <see cref="IdentifiedAfterRow"/>. Only
    /// files Cove added after it are linked.
    /// </summary>
    public DateTimeOffset SinceUtc { get; init; }
}
