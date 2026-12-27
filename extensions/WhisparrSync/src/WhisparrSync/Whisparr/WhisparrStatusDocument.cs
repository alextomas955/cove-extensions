namespace WhisparrSync.Whisparr;

/// <summary>
/// The parts of a <c>system/status</c> answer this extension reads. <c>appName</c> tells Whisparr
/// from Radarr and Sonarr, which share its code base and also declare it.
/// </summary>
internal sealed record WhisparrStatusDocument(
    string? Version,
    string? AppName)
{
    /// <summary>
    /// Null when <paramref name="json"/> is absent or not a JSON object. Never throws, because the
    /// body can come from something other than Whisparr.
    /// </summary>
    public static WhisparrStatusDocument? Parse(string? json)
        => WhisparrPayloadReader.ObjectIn(json) is { } status
            ? new WhisparrStatusDocument(
                WhisparrPayloadReader.Text(status, "version"),
                WhisparrPayloadReader.Text(status, "appName"))
            : null;
}

/// <summary>
/// <c>ContentType</c> is the header as received. A rejected key answers with none.
/// </summary>
internal sealed record StatusReading(string? ContentType, WhisparrStatusDocument? Document);
