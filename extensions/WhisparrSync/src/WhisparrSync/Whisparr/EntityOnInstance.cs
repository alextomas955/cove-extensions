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
/// <c>Scope</c> is null where it is unknown. For a performer it is what Whisparr's fields say, and
/// they are the same for new releases and for all scenes, so a caller also reads what Cove
/// remembers.
/// </para>
/// </remarks>
internal sealed record EntityOnInstance(
    int? EntityId, bool Monitored, bool? ReadsCatalogue, MonitorScope? Scope, int? QualityProfileId)
{
    internal MonitorScope? ScopeInForce => Monitored ? Scope : null;

    internal static EntityOnInstance In(string body)
        => ObjectIn(body) is { } entity
            ? new EntityOnInstance(
                PositiveId(entity),
                WhisparrPayloadReader.Monitored(entity) == true,
                Flag(entity, "monitored"),
                ScopeIn(entity),
                PositiveId(entity, "qualityProfileId"))
            : new EntityOnInstance(null, false, null, null, null);

    // Only the presence of the date gate is read, never its date. No gate is the wider scope.
    private static MonitorScope ScopeIn(JsonObject entity)
        => entity["afterDate"] is null ? MonitorScope.AllScenes : MonitorScope.FutureScenes;
}
