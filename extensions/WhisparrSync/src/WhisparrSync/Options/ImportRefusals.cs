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

    /// <summary>
    /// What the import needs to run again. Null for a delivery whose path or identifier did not fit
    /// its bound.
    /// </summary>
    public ImportRefusalDelivery? Delivery { get; init; }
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

    /// <summary>
    /// Whether <paramref name="later"/> took the place of this file. Whisparr has one file for a scene or a
    /// movie, and deletes the one it replaces.
    /// </summary>
    internal bool IsReplacedBy(ImportRefusalDelivery later)
        => (MovieId ?? RemoteId) is { } replaced
            && replaced == (later.MovieId ?? later.RemoteId)
            && RecordedAt < later.RecordedAt;
}

/// <summary>
/// One Whisparr root's refusals. Each is counted until its file, or the one that replaced it, is taken while it
/// is listed, or until the user dismisses it. Only the newest are listed, so the size does not grow with the library.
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
