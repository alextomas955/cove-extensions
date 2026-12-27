using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>How much of an entity's catalogue a monitor covers.</summary>
/// <remarks>Whisparr's own two names.</remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MonitorScope
{
    /// <summary>Future Scenes: monitor scenes that have not released yet.</summary>
    FutureScenes,

    /// <summary>All Scenes: monitor all scenes except specials.</summary>
    AllScenes,
}

/// <summary>What a caller may say when it asks for an entity to be monitored.</summary>
/// <remarks>
/// A scope and nothing else. There is no identifier member of any kind, so which entity the outbound
/// request touches is not expressible in the request rather than being a value a validation step has
/// to refuse: the route names the Cove entity, and the identifier the instance is given is read from
/// the stored identity row on the server.
/// </remarks>
/// <param name="Scope">
/// How much of the entity's catalogue to cover, or null for the future scenes only. An
/// unrecognised spelling fails to bind, so no value can arrive as a default the caller did not name.
/// </param>
public sealed record MonitorEntityRequest(MonitorScope? Scope);

/// <summary>What asking for one entity's files to be linked produced.</summary>
/// <remarks>
/// Exactly one of the two carries the answer: a refusal taken before anything was sent, or the id
/// of the run that was started.
/// <para>
/// The request has no body at all, so it carries no identifier member for the same reason
/// <see cref="MonitorEntityRequest"/> does not: the route names the Cove entity, and what the
/// instance is told is read on the server from the library's own rows.
/// </para>
/// </remarks>
public sealed record LinkFilesEnqueued(string? JobId, RefusalKind Refusal);

/// <summary>What asking for one entity's scenes in the library to be added produced.</summary>
/// <remarks>
/// Exactly one of the two carries the answer: a refusal taken before anything was sent, or the id
/// of the run that was started.
/// <para>
/// The request has no body at all, so it carries no identifier member for the same reason
/// <see cref="MonitorEntityRequest"/> does not: the route names the Cove entity, and every
/// identifier the instance is given is read on the server from the library's own rows.
/// </para>
/// <para>
/// It carries no count either. What the run did is a line in the host's job list, and a count here
/// would be a number read before the run had offered anything.
/// </para>
/// </remarks>
/// <param name="JobId">The run that started, or null on a refusal.</param>
/// <param name="Refusal">Why no run started.</param>
public sealed record AddMyScenesEnqueued(string? JobId, Refusal Refusal);

/// <summary>Which verb one bulk gesture carries.</summary>
/// <remarks>
/// A verb is written down here only once a route serves it for a single entity. The selection bar
/// offers what the entity menu offers, so a verb reachable in bulk and nowhere else would be a
/// second answer to the same question.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MonitorBulkVerb
{
    /// <summary>Monitor each selected entity, at the scope the request names.</summary>
    Monitor,

    /// <summary>Stop the connected instance monitoring each selected entity.</summary>
    Unmonitor,

    /// <summary>
    /// Ask the connected instance to look for what each selected entity monitors and does not hold.
    /// </summary>
    /// <remarks>
    /// The one verb here that can make an instance download. It changes no flag: an entity the
    /// instance does not monitor is searched over nothing, and the scope each entity is monitored at
    /// is left exactly as it stands.
    /// </remarks>
    SearchAllMonitored,
}

/// <summary>What a caller may say when it asks for a whole selection to be acted on.</summary>
/// <remarks>
/// The ids are Cove's own and nothing else identifying is expressible. Which entity each one names
/// on the instance is read from its stored identity row inside the batch, so an identifier a caller
/// put in the body reaches nothing.
/// <para>
/// Every member is nullable, the verb included. A non-nullable verb binds a body that names none to
/// the first member declared, which would make a selection acted on under a verb nobody named. Null
/// <c>Verb</c> is a refusal rather than a default: the verb decides what the request is.
/// </para>
/// <para>
/// <c>EntityType</c> arrives in the spelling the host's selection bar passed. The bar normalizes
/// only the two media plurals, so studios and performers arrive plural and are matched as they
/// arrive. <c>Scope</c> is null where the verb expresses no scope.
/// </para>
/// </remarks>
public sealed record MonitorBulkRequest(
    string? EntityType, MonitorBulkVerb? Verb, MonitorScope? Scope, int[]? EntityIds);

/// <summary>What one entity's monitoring looks like, as the entity page reads it.</summary>
/// <remarks>
/// Discloses no API key and no part of any response body: only a classified kind and the named
/// values a sentence needs.
/// <para>
/// It carries no count of any sort. A freshly added entity reports a catalogue of zero before any
/// refresh has run, so a count here would be a confident zero this product cannot support.
/// </para>
/// <para>
/// <c>Present</c> null is distinct from false: false says the instance was asked and holds nothing,
/// and null says nothing was established. <c>Scope</c> null is distinct from any particular scope:
/// it says the answer this read carried named none, so the browser must mark no scope at all rather
/// than fall back to a default.
/// </para>
/// <para>
/// <c>Source</c> is the metadata source the instance identifies entities by. It is carried with a
/// refusal about the entity's own links, so the sentence can name the source a link is missing from,
/// and is null on every other answer.
/// </para>
/// <para>
/// <c>WhisparrUrl</c> is the entity's page in Whisparr's own web interface. Only the read carries
/// it, and only where the instance holds the entity.
/// </para>
/// <para>
/// <c>ReadsCatalogue</c> says whether the instance reads in every scene its source lists for the
/// entity. False is an entity it holds and never reads the list of, which is what it creates when one
/// of the entity's scenes is added. True with <c>Monitored</c> false is an entity added for its
/// catalogue alone. Only the read carries it, and it is null on every other answer.
/// </para>
/// <para>
/// <c>JobId</c> names the background run a monitor or a wider scope started, which links the
/// entity's files and monitors the scenes the instance already lists. It is null where none started.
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
    [property: JsonRequired] string? JobId = null)
{
    /// <summary>A refusal naming <paramref name="refusal"/>, with the entity left unmonitored.</summary>
    public static EntityMonitoringView Refused(WhisparrEntityKind kind, Refusal refusal)
        => new(kind, null, false, refusal, null, null);

    /// <summary>
    /// A refusal from resolving the entity's own links, carrying the source they were resolved in.
    /// </summary>
    public static EntityMonitoringView Unidentified(
        WhisparrEntityKind kind, RefusalKind refusal, MetadataSource? source)
        => new(kind, null, false, refusal, null, source);

    /// <summary>The entity's state as the instance reports it.</summary>
    /// <remarks>
    /// <paramref name="scope"/> and <paramref name="present"/> have no defaults. A call site that
    /// never decided either question would otherwise answer a scope the instance did not report, or
    /// answer that the instance holds the entity on the strength of nothing.
    /// </remarks>
    public static EntityMonitoringView State(
        WhisparrEntityKind kind, bool? present, bool monitored, MonitorScope? scope)
        => new(kind, present, monitored, RefusalKind.None, scope, null);
}
