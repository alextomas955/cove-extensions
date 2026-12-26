using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Options;

/// <summary>What the backstop pass could not take, as state rather than as a journal.</summary>
/// <remarks>
/// A fixed member set: a thousand passes leave this the same size as one. The settings page's import
/// banner reads it.
/// </remarks>
internal sealed record ImportHealthAggregate
{
    /// <summary>How many history records a backstop pass could not take, over every pass.</summary>
    /// <remarks>
    /// A running total rather than a streak: the mark moves past a contained record, so this channel
    /// never offers it again and no later success clears the total. Only the reader's dismiss does.
    /// </remarks>
    public int RecordsContained { get; init; }
}

/// <summary>One offending path and why it was not imported.</summary>
internal sealed record ImportRefusalEntry
{
    /// <summary>The longest reported path this keeps.</summary>
    public const int PathMaxLength = 512;

    private readonly string _path = "";

    /// <summary>The path the delivery reported.</summary>
    /// <remarks>
    /// Shortened to <see cref="PathMaxLength"/> here rather than at each writer. A reported path has
    /// no length of its own, and this blob is served whole by the host's bulk extension-data route.
    /// </remarks>
    public string Path
    {
        get => _path;
        init => _path = BoundedText.Shorten(value, PathMaxLength) ?? "";
    }

    public ImportRefusalCause Cause { get; init; }

    /// <summary>What the refused delivery handed the import, so the import can run again.</summary>
    /// <remarks>
    /// Null for a delivery whose path or identifier did not fit its bound. Such an entry cannot be run
    /// again.
    /// </remarks>
    public ImportRefusalDelivery? Delivery { get; init; }
}

/// <summary>The members of one delivery the import reads, besides its path.</summary>
/// <remarks>
/// A null source, identifier or size is what the delivery carried, not an absence of the record.
/// </remarks>
internal sealed record ImportRefusalDelivery
{
    /// <summary>The longest identifier kept. A longer one is not kept at all.</summary>
    /// <remarks>A shortened identifier would name a different scene.</remarks>
    public const int RemoteIdMaxLength = 128;

    public MetadataSource? Source { get; init; }

    public string? RemoteId { get; init; }

    public long? ReportedSize { get; init; }
}

/// <summary>One Whisparr root's refusals since that root's last successful import.</summary>
/// <remarks>
/// <see cref="NewestPaths"/> holds at most <see cref="NewestPathsKept"/> entries. That is a
/// fixed-size design, not a cap on something that grows: a root's line is the same size whatever the
/// library holds, and the refusals are counted rather than listed.
/// <para>
/// <see cref="Root"/> is normalised on the way in, so two spellings of one root differing only by a
/// trailing separator are one entry rather than two.
/// </para>
/// </remarks>
internal sealed record ImportRootRefusals
{
    /// <summary>How many of the newest offending paths one root's line holds.</summary>
    public const int NewestPathsKept = 3;

    private readonly string _root = "";
    private readonly List<ImportRefusalEntry> _newestPaths = [];

    public string Root
    {
        get => _root;
        init => _root = NormaliseRoot(value);
    }

    public int CountSinceLastSuccess { get; init; }

    /// <summary>The newest offending paths, newest first.</summary>
    public List<ImportRefusalEntry> NewestPaths
    {
        get => _newestPaths;
        init => _newestPaths = value.Count <= NewestPathsKept
            ? value
            : [.. value.Take(NewestPathsKept)];
    }

    /// <summary>
    /// <paramref name="root"/> in the one spelling this aggregate stores it under.
    /// </summary>
    /// <remarks>
    /// Trailing separators are dropped, in both spellings, so a reporter that appends one and a
    /// reporter that does not produce the same entry. A root that is nothing but separators keeps
    /// one, so the root of a filesystem stays addressable. Case is left alone: on the platforms
    /// these paths come from, two casings are two different roots.
    /// </remarks>
    public static string NormaliseRoot(string? root)
    {
        if (string.IsNullOrEmpty(root))
        {
            return "";
        }

        var trimmed = root.TrimEnd('/', '\\');
        return trimmed.Length == 0 ? root[..1] : trimmed;
    }
}
