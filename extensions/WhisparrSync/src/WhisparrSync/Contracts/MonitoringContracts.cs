using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>Whisparr's own two names.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MonitorScope
{
    /// <summary>Monitors scenes that have not released yet.</summary>
    FutureScenes,

    /// <summary>Monitors all scenes except specials.</summary>
    AllScenes,
}

/// <summary>
/// The route names the entity. A null <c>Scope</c> is the future scenes only, and an unknown
/// spelling fails to bind.
/// </summary>
public sealed record MonitorEntityRequest(MonitorScope? Scope);

/// <summary>
/// The route names the studio. Null or blank removes the name, and Whisparr then searches for the
/// studio's own. A body without the member is a bad request.
/// </summary>
public sealed record SearchNameChangeRequest([property: JsonRequired] string? SearchName);

public sealed record SearchNameChangeResult(Refusal Refusal);

/// <summary>The route names the kind. The ids are Cove's own.</summary>
public sealed record SceneCountRequest(int[]? EntityIds);

/// <summary>
/// How many scenes the metadata source lists for the entities together, with the ones the user has and
/// the ones on Whisparr's exclusion list.
/// </summary>
/// <remarks>
/// <c>Scenes</c> is null where there is no number, and <c>NotCounted</c> is then every entity.
/// Otherwise <c>NotCounted</c> is the entities that are not in the number: Cove holds no single id of
/// the source for them, or the source did not answer for them. <c>Source</c> is the source Whisparr
/// uses, and null where that was not read. ThePornDB counts a scene once for each of the performers in
/// it, and StashDB counts it once.
/// </remarks>
public sealed record SceneCountView(int? Scenes, int NotCounted, MetadataSource? Source);

/// <summary>Either a refusal, or the id of the run that started.</summary>
public sealed record SyncScenesEnqueued(string? JobId, Refusal Refusal);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MonitorBulkVerb
{
    Monitor,

    Unmonitor,

    /// <summary>
    /// Asks Whisparr to look for what each entity monitors and does not hold. The one verb here
    /// that can start a download. It changes no flag.
    /// </summary>
    SearchAllMonitored,

    /// <summary>
    /// Adds the scenes of the library that Whisparr lacks, unmonitored, and then gives Whisparr the
    /// files of all of them.
    /// </summary>
    SyncScenes,
}

/// <summary>One action on a selection. The ids are Cove's own.</summary>
/// <remarks>
/// A null <c>Verb</c> is refused. A non-nullable one would bind a body that names none to the first
/// member and act under a verb nobody chose. <c>EntityType</c> arrives as Cove's selection bar
/// spells it, which is plural for a studio or performer.
/// </remarks>
public sealed record MonitorBulkRequest(
    string? EntityType, MonitorBulkVerb? Verb, MonitorScope? Scope, int[]? EntityIds);

/// <summary>What Whisparr holds for one entity, as the entity page reads it.</summary>
/// <remarks>
/// <c>Present</c> false says that Whisparr was asked and does not hold the entity. Null says that
/// nothing was established. A null <c>Scope</c> says that the answer named none, so the browser
/// marks no scope.
/// <para>
/// <c>ReadsCatalogue</c> false is an entity whose scene list Whisparr never reads, which is what it
/// creates when one of the entity's scenes is added. True with <c>Monitored</c> false is an entity
/// added for its catalogue alone. Null is an answer to an action, not to a read.
/// </para>
/// <para>
/// <c>Source</c> comes only with a refusal about the entity's own links. <c>WhisparrUrl</c> comes
/// only with a read. <c>JobId</c> is the run a monitor or a wider scope started, and null where
/// none started. No count is given: an entity just added reports a catalogue of zero until Whisparr
/// refreshes it. <c>QualityProfileId</c> comes only with a read, and Whisparr gives the profile to
/// each scene it adds for the entity.
/// </para>
/// <para>
/// <c>SearchName</c> is the name Whisparr searches for instead of the studio's own. Blank is a studio
/// that has none. Null is a performer, a studio Whisparr does not hold, or an answer to an action.
/// </para>
/// </remarks>
// JsonRequired says in the wire document that an answer always carries the member.
public sealed record EntityMonitoringView(
    WhisparrEntityKind Kind,
    bool? Present,
    bool Monitored,
    Refusal Refusal,
    MonitorScope? Scope,
    MetadataSource? Source,
    [property: JsonRequired] string? WhisparrUrl = null,
    [property: JsonRequired] bool? ReadsCatalogue = null,
    [property: JsonRequired] string? JobId = null,
    [property: JsonRequired] int? QualityProfileId = null,
    [property: JsonRequired] string? SearchName = null)
{
    public static EntityMonitoringView Refused(WhisparrEntityKind kind, Refusal refusal)
        => new(kind, null, false, refusal, null, null);

    public static EntityMonitoringView Unidentified(
        WhisparrEntityKind kind, RefusalKind refusal, MetadataSource? source)
        => new(kind, null, false, refusal, null, source);

    // scope and present have no defaults, so a caller cannot report a scope or a presence that
    // Whisparr did not answer.
    public static EntityMonitoringView State(
        WhisparrEntityKind kind, bool? present, bool monitored, MonitorScope? scope)
        => new(kind, present, monitored, RefusalKind.None, scope, null);
}
