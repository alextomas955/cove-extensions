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
/// the queue named no size. <c>Reason</c> is in Whisparr's own words. It is null at every stage but
/// the blocked, the failed and the warned ones, where the queue row gives none, and for an account
/// that may not read files. <c>CanBeRemoved</c> says that the download still runs and that the account may
/// remove it. <c>NeedsADecision</c> says that Whisparr finished it and leaves the import to the user.
/// </summary>
// JsonRequired says in the wire document that an answer always carries the member.
public sealed record SceneDownload(
    SceneDownloadStage Stage,
    int? Percent,
    [property: JsonRequired] string? Reason = null,
    [property: JsonRequired] bool CanBeRemoved = false,
    [property: JsonRequired] bool NeedsADecision = false);

/// <summary><c>Reason</c> is in Whisparr's own words.</summary>
public sealed record SceneDownloadFailure(DateTimeOffset At, string Reason);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum DownloadRemovalOutcome
{
    /// <summary>Every running download is removed, and the scene is not monitored.</summary>
    Removed,

    /// <summary>
    /// No running download was there any more. The scene is not monitored. A finished download can still
    /// be there.
    /// </summary>
    NoDownloadFound,

    /// <summary>
    /// The scene is not monitored, and at least one download goes on, or Whisparr did not say whether one
    /// does.
    /// </summary>
    NotRemoved,

    /// <summary>
    /// No download was touched. Beside <see cref="RefusalKind.DidNotReachWhisparr"/> and <see
    /// cref="RefusalKind.InstanceDidNotReportTheChange"/> the scene can still be unmonitored now.
    /// </summary>
    NothingChanged,
}

/// <summary>
/// <c>Refusal</c> is the first reason why a download goes on or nothing was changed. Where it is <see
/// cref="RefusalKind.DidNotReachWhisparr"/>, Whisparr can still remove a download.
/// </summary>
public sealed record DownloadRemovalResult(DownloadRemovalOutcome Outcome, Refusal Refusal);
