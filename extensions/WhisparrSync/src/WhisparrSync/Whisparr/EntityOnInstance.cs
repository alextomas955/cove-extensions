using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>What an instance says about a studio or performer it holds.</summary>
/// <remarks>
/// <c>EntityId</c> is the instance's own id for the entry, the only one its editor takes. It is null
/// where the answer carried none, and a caller refuses on that rather than substituting another.
/// <para>
/// <c>Monitored</c> is false where the answer states nothing: this paints a state in a browser, so an
/// answer that cannot be read claims less rather than more. An entity that is only tracked, with its
/// flag set and new items unwanted, is not monitored.
/// </para>
/// <para>
/// The instance reads a catalogue in only for an entity whose own monitored flag is set, whatever it
/// then wants of what arrives. <c>ReadsCatalogue</c> is that flag, and is null where it was not stated.
/// </para>
/// <para>
/// <c>Scope</c> is the scope the entity has once it is monitored. Null is not a scope: it says which
/// one is unknown, and a performer has none, because this product sets no date gate on one.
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

    // The gate's presence is the whole reading. The value is never read and never compared against a
    // clock: what a scope covers on either side of that date is the instance's to decide. An absent
    // gate is the wider scope.
    private static MonitorScope? ScopeIn(WhisparrEntityKind kind, JsonObject entity)
    {
        if (kind != WhisparrEntityKind.Studio)
        {
            return null;
        }

        return entity["afterDate"] is null ? MonitorScope.AllScenes : MonitorScope.FutureScenes;
    }
}
