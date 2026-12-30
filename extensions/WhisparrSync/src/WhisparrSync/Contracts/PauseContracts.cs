using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>
/// Whisparr takes new releases by itself in two ways: it reads the feeds of the indexers on an
/// interval, and it searches the indexers. A pause turns off both.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum DownloadsPauseState
{
    /// <summary>Cove paused nothing, and at least one of the two ways is on.</summary>
    Running,

    /// <summary>
    /// Cove paused the downloads, and at least one of the two ways is on. A request failed, or somebody
    /// or another program turned it on in Whisparr.
    /// </summary>
    PartlyPaused,

    /// <summary>Cove paused the downloads, and both ways are off.</summary>
    Paused,

    /// <summary>Both ways are off and Cove did not do it, so Cove cannot turn them on again.</summary>
    OffInWhisparr,

    /// <summary>Whisparr has no indexers and Cove holds no pause, so there is nothing to pause.</summary>
    NoIndexers,

    /// <summary>Whisparr's settings could not be read, so nothing is known about the two ways.</summary>
    NotRead,
}

/// <remarks>
/// <c>PausedAtUtc</c> is when Cove paused the downloads, and null where Cove holds no pause.
/// <c>ReadsNewReleases</c> says whether Whisparr reads the feeds, and <c>SearchesAutomatically</c>
/// whether it searches at least one indexer by itself. <c>HasProwlarrIndexer</c> says whether one of
/// the indexers comes from Prowlarr, also where it does not search. All three are null in <see
/// cref="DownloadsPauseState.NotRead"/>, and <c>NotReadBecause</c> is none in every other state.
/// </remarks>
public sealed record DownloadsPauseView(
    DownloadsPauseState State,
    DateTimeOffset? PausedAtUtc,
    bool? ReadsNewReleases,
    bool? SearchesAutomatically,
    bool? HasProwlarrIndexer,
    RefusalKind NotReadBecause);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum DownloadsPauseOutcome
{
    /// <summary>The settings read after the change show it.</summary>
    Done,

    /// <summary>
    /// Cove holds no pause, so nothing was sent. The user resumed in another window.
    /// </summary>
    NothingPaused,

    /// <summary>
    /// Cove could not store what a resume needs, so nothing was sent. The Whisparr address changed
    /// meanwhile, or Cove cannot read its own stored settings.
    /// </summary>
    NotStored,

    /// <summary>
    /// Whisparr is not connected, or gave no answer that says whether it took the change.
    /// </summary>
    NotAnswered,

    /// <summary>Whisparr refused a change, or its settings do not show it.</summary>
    Refused,
}

/// <summary><c>Pause</c> is read after the action.</summary>
public sealed record DownloadsPauseResult(DownloadsPauseOutcome Outcome, DownloadsPauseView Pause);
