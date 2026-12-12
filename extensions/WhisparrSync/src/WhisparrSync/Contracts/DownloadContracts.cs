using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>Where one scene's download stands in the instance's queue.</summary>
/// <remarks>
/// Read from the queue row's status and its tracked download state, in the order the instance's own
/// queue view reads them, so a scene reads the stage that view shows for it.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SceneDownloadStage
{
    /// <summary>The download client holds the release and has not started it.</summary>
    Queued,

    /// <summary>The download client is fetching the release.</summary>
    Downloading,

    /// <summary>The download client holds the release and has paused it.</summary>
    Paused,

    /// <summary>The instance is holding the release back: a delay profile, or no download client.</summary>
    Pending,

    /// <summary>The release finished and the instance has not imported it yet.</summary>
    WaitingToImport,

    /// <summary>The instance is importing the finished release.</summary>
    Importing,

    /// <summary>The release finished and the instance cannot import it on its own.</summary>
    ImportBlocked,

    /// <summary>The release finished and no import step is named.</summary>
    Downloaded,

    /// <summary>The download client or the instance reported the download failed.</summary>
    DownloadFailed,

    /// <summary>The release finished and its import failed.</summary>
    ImportFailed,

    /// <summary>The download client reported a warning about the release.</summary>
    Warning,
}

/// <summary>One scene's entry in the instance's queue.</summary>
/// <remarks>
/// <c>Percent</c> is how much of the release has arrived, whole percent rounded down. It is set
/// while the release is downloading or paused, and null at every other stage or where the queue
/// named no size.
/// </remarks>
public sealed record SceneDownload(SceneDownloadStage Stage, int? Percent);
