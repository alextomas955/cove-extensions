using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>How sure this extension is that a release is the scene.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ReleaseMatch
{
    Likely,

    /// <summary>As likely, but the release states another date, or Whisparr matched it to another scene.</summary>
    Possible,

    Other,
}

/// <summary>What the name of a release and the scene have in common.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ReleaseFact
{
    /// <summary>Whisparr itself says that the release is this scene.</summary>
    MatchedByWhisparr,

    Title,

    SceneNumber,

    Studio,

    Performer,

    Date,
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ReleaseSending
{
    NotSent,

    /// <summary>Whisparr has not answered yet.</summary>
    Sending,

    Sent,

    /// <summary>No answer arrived, so Whisparr can have sent it.</summary>
    NotConfirmed,
}

/// <summary>One release that an indexer of Whisparr offers.</summary>
/// <remarks>
/// <c>Id</c> names it inside its own search only. <c>Title</c> is the name as the indexer gives it.
/// <c>Seeders</c> and <c>Leechers</c> are null for Usenet, and where the indexer does not say.
/// <c>Facts</c> is empty for a release that is neither likely nor possible. <c>OtherDate</c> is a date as the
/// name spells it, and null where the name states none or states the date of the scene.
/// <c>Rejections</c> are Whisparr's own reasons for not downloading it by itself. It is empty where Whisparr
/// would download it. <c>PageUrl</c> is its page at the indexer, and null where the indexer gives none that
/// is safe to show. <c>DownloadedAt</c> is when Whisparr downloaded this release for the scene before.
/// </remarks>
public sealed record FoundRelease(
    int Id,
    string Title,
    string? Indexer,
    long? SizeBytes,
    DateTimeOffset? PublishedAt,
    string? Quality,
    int? Seeders,
    int? Leechers,
    bool FromUsenet,
    ReleaseMatch Match,
    IReadOnlyList<ReleaseFact> Facts,
    string? OtherDate,
    bool MatchedToAnotherScene,
    IReadOnlyList<string> Rejections,
    ReleaseSending Sending,
    string? PageUrl,
    DateTimeOffset? DownloadedAt,
    bool DownloadFailed);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ReleaseSearchStage
{
    /// <summary>Nothing was searched, or the list is too old for Whisparr to download from.</summary>
    None,

    /// <summary>The search is in Cove's job list, behind other jobs.</summary>
    Waiting,

    Searching,

    Found,

    /// <summary>The search ended without a list. The refusal says why, or is none where only the job
    /// does.</summary>
    Failed,

    /// <summary>The job was cancelled.</summary>
    Stopped,
}

/// <summary>What the last search for the releases of one scene found.</summary>
/// <remarks>
/// <c>SearchId</c> and <c>SearchedAt</c> are null unless releases were found or none were there.
/// <c>NoIndexerToAsk</c> says that none was found because no indexer in Whisparr allows a search that a
/// person starts. The likely releases come first, then the possible ones. <c>Scene</c> is null where nothing
/// was searched.
/// </remarks>
public sealed record FoundReleasesView(
    ReleaseSearchStage Stage,
    RefusalKind Refusal,
    string? SearchId,
    DateTimeOffset? SearchedAt,
    bool NoIndexerToAsk,
    IReadOnlyList<FoundRelease> Releases,
    [property: JsonRequired] SceneOfReleases? Scene = null)
{
    /// <summary>A video of the library can be this scene. Only the Missing tab asks, and only beside a
    /// list.</summary>
    [JsonRequired]
    public bool LibraryMayHaveScene { get; init; }

    /// <summary>Null too where the account may see none of the videos.</summary>
    [JsonRequired]
    public MissingOwnedCopy? OwnedCopy { get; init; }
}

/// <summary>The scene as Whisparr has it. A better release replaces its file.</summary>
/// <remarks>
/// <c>FileQuality</c> and <c>FileSizeBytes</c> are of the file that Whisparr has. <c>Url</c> is the scene's
/// page at <c>SourceName</c>, the metadata source. Both are null where Cove could not read which source
/// Whisparr uses.
/// </remarks>
public sealed record SceneOfReleases(
    string? Title,
    string? Studio,
    DateOnly? ReleasedOn,
    IReadOnlyList<string> Performers,
    bool HasFile,
    string? FileQuality,
    long? FileSizeBytes,
    string? CoverUrl,
    int? Minutes,
    string? Url,
    string? SourceName);

/// <summary>The refusal is none where the search started, or one is under way.</summary>
public sealed record ReleaseSearchStarted(Refusal Refusal);

/// <summary>
/// Each member is nullable, so that a body without it is refused as a search that is gone.
/// </summary>
public sealed record ReleaseDownloadRequest(string? SearchId, int? ReleaseId);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ReleaseDownloadOutcome
{
    /// <summary>Whisparr gave the release to its download client.</summary>
    Sent,

    /// <summary>It was sent before, or another press waits for the answer.</summary>
    AlreadySent,

    /// <summary>Whisparr keeps what it found for a short time only.</summary>
    ListIsTooOld,

    /// <summary>The indexer did not give the file, or the download client refused it. It can have the release
    /// already.</summary>
    CouldNotBeSent,

    /// <summary>Whisparr has no download client for it, or the client did not take it.</summary>
    DownloadClientDidNotTakeIt,

    /// <summary>Whisparr can have sent it all the same.</summary>
    NotConfirmed,

    /// <summary>Nothing was sent to Whisparr. The refusal says why.</summary>
    Refused,
}

/// <summary>
/// <c>Reason</c> is Whisparr's own sentence, where it gave one and the account may read files.
/// </summary>
public sealed record ReleaseDownloadResult(
    ReleaseDownloadOutcome Outcome, RefusalKind Refusal, string? Reason);
