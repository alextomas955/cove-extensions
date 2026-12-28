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
/// <c>Scope</c> is null where it is unknown, and always for a performer, because this extension
/// sets no date gate on one.
/// </para>
/// </remarks>
internal sealed record EntityOnInstance(int? EntityId, bool Monitored, bool? ReadsCatalogue, MonitorScope? Scope)
{
    internal MonitorScope? ScopeInForce => Monitored ? Scope : null;

    internal static EntityOnInstance In(WhisparrEntityKind kind, string body)
        => ObjectIn(body) is { } entity
            ? new EntityOnInstance(
                PositiveId(entity),
                WhisparrPayloadReader.Monitored(entity) == true,
                Flag(entity, "monitored"),
                ScopeIn(kind, entity))
            : new EntityOnInstance(null, false, null, null);

    // Only the presence of the gate is read, never its date. No gate is the wider scope.
    private static MonitorScope? ScopeIn(WhisparrEntityKind kind, JsonObject entity)
    {
        if (kind != WhisparrEntityKind.Studio)
        {
            return null;
        }

        return entity["afterDate"] is null ? MonitorScope.AllScenes : MonitorScope.FutureScenes;
    }
}
