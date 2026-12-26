namespace WhisparrSync.Import;

/// <summary>Which video a remote identifier names, or why none can be named.</summary>
/// <remarks>
/// Exactly one of the three states is reachable, and nothing outside <see cref="CoveLibraryPort"/>
/// can construct a reading in which more than one is set.
/// </remarks>
internal sealed record IdentityResolution
{
    private IdentityResolution(int? videoId, bool ambiguous)
    {
        VideoId = videoId;
        Ambiguous = ambiguous;
    }

    /// <summary>The one video carrying the identifier, or null when there is not exactly one.</summary>
    public int? VideoId { get; }

    /// <summary>Whether more than one video carries the identifier.</summary>
    public bool Ambiguous { get; }

    /// <summary>No video carries the identifier. A normal state, not an error.</summary>
    public static IdentityResolution Unmatched { get; } = new(null, false);

    /// <summary>More than one video carries it, so no video can be named.</summary>
    public static IdentityResolution TooMany { get; } = new(null, true);

    internal static IdentityResolution At(int videoId) => new(videoId, false);
}
