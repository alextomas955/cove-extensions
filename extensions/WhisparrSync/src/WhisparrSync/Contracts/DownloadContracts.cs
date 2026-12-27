using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>
/// Worked out from the queue row's status and tracked download state in the order Whisparr's own
/// queue view reads them, so both show the same stage.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SceneDownloadStage
{
    Queued,

    Downloading,

    Paused,

    /// <summary>
    /// Whisparr is holding the release back: a delay profile, or no download client.
    /// </summary>
    Pending,

    WaitingToImport,

    Importing,

    /// <summary>The release finished and Whisparr cannot import it on its own.</summary>
    ImportBlocked,

    /// <summary>The release finished and Whisparr names no import step.</summary>
    Downloaded,

    DownloadFailed,

    ImportFailed,

    /// <summary>The download client reported a warning about the release.</summary>
    Warning,
}

/// <summary>
/// <c>Percent</c> is rounded down. It is null at every stage but downloading and paused, and where
/// the queue named no size.
/// </summary>
public sealed record SceneDownload(SceneDownloadStage Stage, int? Percent);
