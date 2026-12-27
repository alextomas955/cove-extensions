namespace WhisparrSync.Whisparr;

/// <summary>
/// The parts of a Whisparr <c>system/status</c> response this extension reads.
/// </summary>
/// <remarks>
/// Not a mirror of Whisparr's document: members nothing here reads are ignored.
/// <para>
/// <c>appName</c> tells Whisparr from not-Whisparr: its Radarr and Sonarr siblings are forks of one
/// codebase and all declare it. A version string absent from the body reads as null.
/// </para>
/// </remarks>
internal sealed record WhisparrStatusDocument(
    string? Version,
    string? AppName)
{
    /// <summary>
    /// Parses <paramref name="json"/>, or returns null when it is absent, unparseable, or not a JSON
    /// object.
    /// </summary>
    /// <remarks>
    /// Never throws. A body that came from something other than the API is an input to the failure
    /// classification, which has a kind for it, not an error.
    /// </remarks>
    public static WhisparrStatusDocument? Parse(string? json)
        => WhisparrPayloadReader.ObjectIn(json) is { } status
            ? new WhisparrStatusDocument(
                WhisparrPayloadReader.Text(status, "version"),
                WhisparrPayloadReader.Text(status, "appName"))
            : null;
}

/// <summary>What a status answer said, whatever its status.</summary>
/// <remarks>
/// <c>ContentType</c> is the header as received, unparsed. A rejected key answers with none.
/// </remarks>
internal sealed record StatusReading(string? ContentType, WhisparrStatusDocument? Document);
