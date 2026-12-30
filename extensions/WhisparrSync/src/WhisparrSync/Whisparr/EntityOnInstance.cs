using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What Whisparr says about a studio or performer it holds.</summary>
/// <remarks>
/// <c>EntityId</c> is Whisparr's own id for the entry. Where it is null a caller refuses, because
/// the editor takes no other.
/// <para>
/// <c>Monitored</c> is false where the answer states nothing, and for an entity that is only
/// tracked, whose flag is set and new items are not wanted.
/// </para>
/// <para>
/// <c>ReadsCatalogue</c> is Whisparr's own monitored flag: Whisparr reads in a catalogue only for
/// an entity that has it. Null where it was not stated.
/// </para>
/// <para>
/// <c>Scope</c> is null where it is unknown.
/// </para>
/// <para>
/// <c>SearchName</c> is what Whisparr searches for instead of a studio's own name. It is blank for a
/// studio that has none, and null for a performer.
/// </para>
/// </remarks>
internal sealed record EntityOnInstance(
    int? EntityId,
    bool Monitored,
    bool? ReadsCatalogue,
    MonitorScope? Scope,
    int? QualityProfileId,
    string? SearchName)
{
    internal MonitorScope? ScopeInForce => Monitored ? Scope : null;

    internal static EntityOnInstance In(string body, WhisparrEntityKind kind)
        => ObjectIn(body) is { } entity
            ? new EntityOnInstance(
                PositiveId(entity),
                WhisparrPayloadReader.Monitored(entity) == true,
                Flag(entity, "monitored"),
                ScopeIn(entity),
                PositiveId(entity, "qualityProfileId"),
                SearchNameIn(entity, kind))
            : new EntityOnInstance(null, false, null, null, null, null);

    // Whisparr leaves the member out where the studio has no search name.
    private static string? SearchNameIn(JsonObject entity, WhisparrEntityKind kind)
        => kind is WhisparrEntityKind.Studio ? NonBlankText(entity, "searchTitle") ?? "" : null;

    // Only the presence of the date gate is read, never its date. No gate is the wider scope.
    private static MonitorScope ScopeIn(JsonObject entity)
        => entity["afterDate"] is null ? MonitorScope.AllScenes : MonitorScope.FutureScenes;
}
