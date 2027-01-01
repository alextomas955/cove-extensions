using WhisparrSync.Contracts;
using WhisparrSync.Paths;

namespace WhisparrSync.Options;

internal sealed record ImportRefusalEntry
{
    public const int PathMaxLength = 512;

    private readonly string _path = "";

    /// <summary>
    /// Shortened here, because a delivery decides the length and Cove's bulk extension-data route
    /// serves this blob whole.
    /// </summary>
    public string Path
    {
        get => _path;
        init => _path = BoundedText.Shorten(value, PathMaxLength) ?? "";
    }

    public ImportRefusalCause Cause { get; init; }

    /// <summary>Whisparr's own id of the scene or movie, null where Whisparr did not say it.</summary>
    public int? HeldId { get; init; }

    /// <summary>
    /// What the import needs to run again. Null for a delivery whose path or identifier did not fit
    /// its bound.
    /// </summary>
    public ImportRefusalDelivery? Delivery { get; init; }

    /// <summary>Whether this entry is of the file that Whisparr has at <paramref name="path"/>.</summary>
    public bool IsOf(string path) => Path == BoundedText.Shorten(path, PathMaxLength);
}

/// <summary>A null member is what the delivery carried.</summary>
internal sealed record ImportRefusalDelivery
{
    /// <summary>
    /// A longer identifier is not kept at all, because a shortened one would name a different
    /// scene or movie.
    /// </summary>
    public const int RemoteIdMaxLength = 128;

    public MetadataSource? Source { get; init; }

    public string? RemoteId { get; init; }

    /// <summary>What Whisparr calls a movie. A movie has no <see cref="RemoteId"/>.</summary>
    public string? MovieId { get; init; }

    public long? ReportedSize { get; init; }

    /// <summary>By Whisparr's own clock.</summary>
    public DateTimeOffset? RecordedAt { get; init; }

    /// <summary>Whether Whisparr took the file where it was, and downloaded nothing.</summary>
    public bool IsInPlace { get; init; }
}

/// <summary>
/// One Whisparr root's refusals. Each is counted until its file is taken or Whisparr deletes it, while it is
/// listed, or until the user dismisses it. Only the newest are listed, so the size does not grow with the library.
/// </summary>
internal sealed record ImportRootRefusals
{
    public const int NewestPathsKept = 3;

    private readonly string _root = "";
    private readonly List<ImportRefusalEntry> _newestPaths = [];

    public string Root
    {
        get => _root;
        init => _root = PathText.NormaliseRoot(value);
    }

    public int CountSinceLastSuccess { get; init; }

    /// <summary>Newest first.</summary>
    public List<ImportRefusalEntry> NewestPaths
    {
        get => _newestPaths;
        init => _newestPaths = value.Count <= NewestPathsKept
            ? value
            : [.. value.Take(NewestPathsKept)];
    }
}
