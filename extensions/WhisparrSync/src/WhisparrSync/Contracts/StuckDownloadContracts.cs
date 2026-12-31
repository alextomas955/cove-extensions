using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>
/// How many finished downloads wait in Whisparr for the user. Null is a queue that was not read. Zero
/// does not say that nothing waits, because Whisparr leaves out the downloads of a client it cannot
/// reach.
/// </summary>
public sealed record StuckDownloadCount(int? Count);

/// <summary>
/// <c>Count</c> is as in <see cref="StuckDownloadCount"/>. <c>Downloads</c> holds the first of
/// them: the ones Cove can import before the others, and the oldest first. <c>MayDeleteFiles</c> is what the
/// account may do.
/// </summary>
public sealed record StuckDownloadsView(int? Count, IReadOnlyList<StuckDownload> Downloads, bool MayDeleteFiles);

/// <summary>
/// <c>Name</c> is what the download client calls the download. <c>Scene</c> is null where Whisparr
/// knows no scene for it, and where <c>IsNotAScene</c> says that it is for a movie or a JAV title.
/// <c>Reason</c> is in Whisparr's own words, and null for an account that may not
/// read files. <c>MayImport</c> is what the queue alone can say. The import checks more. <c>HeldId</c> is
/// Whisparr's own id of the scene, movie or JAV title, and null where the download cannot be rejected.
/// </summary>
public sealed record StuckDownload(
    string DownloadId,
    string Name,
    int? HeldId,
    StuckDownloadScene? Scene,
    bool IsNotAScene,
    string? Reason,
    bool MayImport);

/// <summary>
/// The scene Whisparr would import the download as. It is what Whisparr searched for, and no proof that
/// the file is that scene. <c>Id</c> is Whisparr's own. <c>HasFile</c> is false where
/// the scene got its file while the download waited. <c>Url</c> is the scene's page at <c>SourceName</c>, the metadata source.
/// Both are null where Cove could not read which source Whisparr uses.
/// </summary>
public sealed record StuckDownloadScene(
    int Id,
    string Title,
    string? StudioName,
    string? ReleaseDate,
    string? CoverUrl,
    IReadOnlyList<string> Performers,
    bool HasFile,
    string? Url,
    string? SourceName);

/// <summary>
/// What Whisparr does next if the user rejects a download. <c>Title</c> is what it downloaded the release for,
/// which can be another scene than the one its name fits. It is empty where <c>Search</c> is unknown.
/// </summary>
public sealed record StuckAfterReject(StuckNextSearch Search, string Title)
{
    internal static readonly StuckAfterReject Unknown = new(StuckNextSearch.Unknown, "");
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum StuckNextSearch
{
    /// <summary>Whisparr did not say.</summary>
    Unknown,

    Searches,

    NotMonitored,

    NotReleased,

    TurnedOff,

    /// <summary>The user picked the release in Whisparr, which then searches again for other releases only.</summary>
    Picked,

    /// <summary>
    /// Whisparr searches no indexer by itself. A pause of the downloads does this, and the search is not made
    /// up for after it.
    /// </summary>
    NoIndexer,
}

/// <summary><c>SceneId</c> is the scene the user compared the download with.</summary>
public sealed record StuckImportRequest(string? DownloadId, int? SceneId);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum StuckImportOutcome
{
    /// <summary>
    /// Whisparr took the command. <see cref="StuckImportProgress"/> says how it ended.
    /// </summary>
    Sent,

    AlreadyImporting,

    /// <summary>Imported or removed since the user saw it, or now for another scene.</summary>
    NoLongerWaiting,

    SeveralFiles,

    /// <summary>An import would replace the file.</summary>
    SceneHasFile,

    /// <summary><c>Objection</c> holds what Whisparr said.</summary>
    WhisparrObjects,

    /// <summary>Whisparr could not open the file, or read no quality from it.</summary>
    FileNotRead,

    /// <summary><c>Refusal</c> says why.</summary>
    NotSent,
}

/// <summary>
/// <c>Refusal</c> is none beside every outcome but <see cref="StuckImportOutcome.NotSent"/>.
/// <c>Objection</c> is in Whisparr's own words, and null for an account that may not read files.
/// </summary>
public sealed record StuckImportResult(
    StuckImportOutcome Outcome, RefusalKind Refusal, string? Objection);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum StuckImportState
{
    Importing,

    Imported,

    /// <summary>
    /// The import ended and the scene has no file. Whisparr states the reason in its own log only.
    /// </summary>
    NotImported,

    /// <summary>Whisparr did not answer, so nothing is known.</summary>
    NotRead,
}

/// <summary>What became of an import that Whisparr took.</summary>
public sealed record StuckImportProgress(StuckImportState State);

/// <summary><c>HeldId</c> is what the user saw the download listed for.</summary>
public sealed record StuckRejectRequest(string? DownloadId, int? HeldId);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum StuckRejectOutcome
{
    /// <summary>The release is blocked, and the download is off Whisparr's queue.</summary>
    Rejected,

    /// <summary>Imported or removed since the user saw it, or now for something else.</summary>
    NoLongerWaiting,

    /// <summary>Whisparr imports a file for the same scene, and it can be this one.</summary>
    Importing,

    /// <summary>Whisparr has no record of the release, so it would block nothing.</summary>
    NoRecord,

    /// <summary><c>Refusal</c> says why.</summary>
    NotRejected,
}

/// <summary>
/// <c>Refusal</c> is none beside every outcome but <see cref="StuckRejectOutcome.NotRejected"/>.
/// </summary>
public sealed record StuckRejectResult(StuckRejectOutcome Outcome, RefusalKind Refusal);
