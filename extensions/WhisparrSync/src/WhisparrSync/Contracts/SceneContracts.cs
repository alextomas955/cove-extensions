using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SceneBatchVerb
{
    Add,

    Monitor,

    Unmonitor,

    /// <summary>Looks only for the scenes Whisparr holds and monitors.</summary>
    Search,

    /// <summary>Stops monitoring each scene too.</summary>
    Exclude,

    RemoveExclusion,

    /// <summary>
    /// Looks for a better file for each scene whose file is below the quality its profile stops at.
    /// Whisparr need not monitor the scene, and this never monitors it.
    /// </summary>
    SearchBetterFiles,
}

/// <summary>
/// Every member is nullable, so a body that names none gets this extension's own refusal, with a
/// code the browser can read, instead of a bind failure. <c>CoveIds</c> can repeat an id.
/// </summary>
public sealed record SceneBatchRequest(
    string? EntityType, SceneBatchVerb? Verb, int[]? CoveIds);

/// <summary>
/// <c>SearchIsWithWhisparr</c> says that Whisparr holds the search command, read back by its id.
/// False with no refusal is a search Whisparr accepted and that read did not confirm. It says
/// nothing about a download.
/// </summary>
public sealed record SceneActionResult(Refusal Refusal, bool SearchIsWithWhisparr)
{
    // Only for the summary of a selection. A click reads the scene again.
    internal bool StillMonitored { get; init; }
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum VideoItemType
{
    Scene,

    /// <summary>A feature movie that Whisparr downloaded.</summary>
    Movie,
}

/// <summary>What Whisparr holds for one scene, as the scene tab reads it. The tab draws no row for
/// a null.</summary>
/// <remarks>
/// <c>CutoffName</c> is the quality the profile stops taking better files at, and null where the
/// profile allows no upgrades. <c>ProfileReadDidNotComplete</c> says that the profile was not read,
/// so the two values taken from it are missing for that reason.
/// <para>
/// <c>CoveFileNotInWhisparr</c> says that the library holds a file and Whisparr's entry has none.
/// Whisparr downloads a monitored scene in that state again. <c>Source</c> comes only with a
/// refusal about the scene's own links. <c>QualityProfileId</c> is Whisparr's own id of the scene's
/// profile. <c>Downloads</c> has one entry for each download of the scene, and is empty where the queue
/// names none or was not read. <c>LastDownloadFailure</c> is null while the scene is in the queue, and
/// once a later download of it was imported. An account that may not read files never gets it.
/// </para>
/// <para>
/// <c>FileFitsScene</c> is Whisparr's own comparison of its file with the hashes of the scene. False is
/// a file whose hashes name another scene. It is null where Whisparr did not compare them, or has no
/// file.
/// </para>
/// <para>
/// A video whose <c>ItemType</c> is a movie has only its state, its quality and its page in Whisparr. The
/// state is never excluded. The item type is this extension's own record, so a refusal carries it too.
/// </para>
/// </remarks>
// JsonRequired says in the wire document that an answer always carries the member.
public sealed record SceneDetailView(
    RefusalKind Refusal,
    WhisparrEntityState State,
    string? QualityName,
    string? QualityProfileName,
    string? CutoffName,
    bool ProfileReadDidNotComplete,
    MetadataSource? Source,
    bool CoveFileNotInWhisparr,
    IReadOnlyList<SceneDownload> Downloads,
    [property: JsonRequired] int? QualityProfileId = null,
    [property: JsonRequired] SceneDownloadFailure? LastDownloadFailure = null,
    [property: JsonRequired] string? WhisparrUrl = null,
    [property: JsonRequired] bool? FileFitsScene = null)
{
    [JsonRequired]
    public VideoItemType ItemType { get; init; }
}

/// <summary>
/// Either a refusal, or the id of the run that started. The run reads the scene's entry itself, so
/// a scene Whisparr does not hold is reported in the run's summary, not here.
/// </summary>
public sealed record SceneLinkEnqueued(string? JobId, RefusalKind Refusal);
