namespace WhisparrSync.Options;

/// <summary>How far the job that links new files has come.</summary>
internal sealed record LinkAfterScanMark
{
    /// <summary>When the setting was turned on. Only files Cove added after it are linked.</summary>
    public DateTimeOffset SinceUtc { get; init; }

    public AddedFileCursor Files { get; init; } = new();

    /// <summary>
    /// The last of Cove's video identifier rows the job has read, null before its first run.
    /// </summary>
    /// <remarks>Through it the job reaches a file it passed while its scene had no identifier.</remarks>
    public IdentifierCursor? Identified { get; init; }

    // Every file Cove has at that instant is before the mark.
    internal static LinkAfterScanMark TurnedOnAt(DateTimeOffset now)
        => new() { SinceUtc = now, Files = new AddedFileCursor { AddedAtUtc = now, FileId = int.MaxValue } };
}

/// <summary>The last file Cove added that the job has passed.</summary>
/// <remarks>
/// A file comes after it when Cove added it later, or at the same instant with a higher file id.
/// Several files can share one instant, so the instant alone would leave out a file that shares it
/// with the last one a page reached.
/// </remarks>
internal sealed record AddedFileCursor
{
    public DateTimeOffset AddedAtUtc { get; init; }

    public int FileId { get; init; }

    public FailedAt? FailedAt { get; init; }
}

/// <summary>One of Cove's video identifier rows, by the number Cove gave it.</summary>
/// <remarks>
/// Cove numbers these rows in the order it adds them, so a row after this one is an identifier set later.
/// </remarks>
internal sealed record IdentifierCursor
{
    public int RowId { get; init; }

    public FailedAt? FailedAt { get; init; }
}

/// <summary>What the job stopped at just after a cursor, because Whisparr's answer could not be read.</summary>
/// <remarks>
/// <c>Unread</c> is the scene's identifier, or the library path of its file where the missing answer was
/// about the path, because every scene in it meets the same one. <c>Runs</c> counts the Cove scans whose
/// job stopped there. A job that only a video's update started counts nothing. Any move of the cursor
/// resets the count, and so does another scene at the same position.
/// </remarks>
internal sealed record FailedAt
{
    public string Unread { get; init; } = "";

    public int Runs { get; init; }
}
