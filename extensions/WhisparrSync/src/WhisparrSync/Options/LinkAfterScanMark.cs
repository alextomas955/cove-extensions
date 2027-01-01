namespace WhisparrSync.Options;

internal sealed record LinkAfterScanMark
{
    private readonly AddedFileCursor? _files;

    /// <summary>
    /// When the setting was turned on. Only files Cove added after it are linked.
    /// </summary>
    public DateTimeOffset SinceUtc { get; init; }

    /// <summary>Whether a scene that Whisparr does not have is added.</summary>
    public bool AddsMissing { get; init; }

    /// <remarks>
    /// Stands at <see cref="SinceUtc"/> until it is set. A new cursor would stand before every file in
    /// the library, and the job would link them all.
    /// </remarks>
    public AddedFileCursor Files
    {
        get => _files ?? StartingAt(SinceUtc);
        init => _files = value;
    }

    /// <summary>
    /// The last of Cove's video identifier rows the job has read, null before its first run.
    /// Through it the job reaches a file it passed while its scene had no identifier.
    /// </summary>
    public IdentifierCursor? Identified { get; init; }

    internal static LinkAfterScanMark TurnedOnAt(DateTimeOffset now)
        => new() { SinceUtc = now, Files = StartingAt(now) };

    // Every file Cove has at that instant is before the mark.
    private static AddedFileCursor StartingAt(DateTimeOffset since)
        => new() { AddedAtUtc = since, FileId = int.MaxValue };
}

/// <summary>Several files can share one instant, so the file id decides between those.</summary>
internal sealed record AddedFileCursor
{
    public DateTimeOffset AddedAtUtc { get; init; }

    public int FileId { get; init; }

    public FailedAt? FailedAt { get; init; }
}

/// <summary>
/// Cove numbers these rows in the order it adds them, so a row after this one is an identifier set
/// later.
/// </summary>
internal sealed record IdentifierCursor
{
    public int RowId { get; init; }

    public FailedAt? FailedAt { get; init; }
}

/// <summary>What the job stopped at just after a cursor, because Whisparr's answer could not be
/// read.</summary>
/// <remarks>
/// <c>Unread</c> is the scene's identifier, or the library path of its file where the missing
/// answer was about the path, because every scene in it meets the same one. <c>Runs</c> counts the
/// Cove scans whose job stopped there, and not a job that only a video's update started. Any move
/// of the cursor resets the count, and so does another scene at the same position.
/// </remarks>
internal sealed record FailedAt
{
    public string Unread { get; init; } = "";

    public int Runs { get; init; }
}
