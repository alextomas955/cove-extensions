using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// Presence is read from the status and the monitored flag from the body. A refused add is
// classified from the status alone: the refusal body carries a full .NET stack trace, and a field
// nothing reads cannot reach a user or a log line.
//
// A refusal is never inferred from a success. An add the instance did not understand answers a
// created status and an echo with the field dropped, so the evidence a monitor took effect is what
// a later read reports, not the status of the write.
internal static class MonitoringProjector
{
    internal enum EntityReading
    {
        Held,

        NotHeld,

        Refused,
    }

    internal readonly record struct EntityAnswer(EntityReading Reading, MonitorRefusalKind Refusal);

    // A refusal the answering seam established wins over the status: the answer then carries no
    // status about the entity, and reading one would report the wrong reason.
    internal static EntityAnswer Classify(WhisparrResponse answered)
    {
        ArgumentNullException.ThrowIfNull(answered);

        if (answered.Refusal is not MonitorRefusalKind.None)
        {
            return new EntityAnswer(EntityReading.Refused, answered.Refusal);
        }

        var reading = answered.StatusCode switch
        {
            200 => EntityReading.Held,
            404 => EntityReading.NotHeld,
            _ => EntityReading.Refused,
        };

        return new EntityAnswer(
            reading,
            reading == EntityReading.Refused
                ? MonitorRefusalKind.InstanceRefused
                : MonitorRefusalKind.None);
    }

    // Null in either member means the answer established neither.
    internal readonly record struct EntityPresence(bool? Present, bool? Monitored);

    // The single-entity read and the card batch both go through here, so they cannot disagree about
    // the same instance answer. Not held answers a false flag, not a null one: the instance was
    // asked and holds no entry, which is established rather than unknown.
    internal static EntityPresence PresenceOf(EntityReading reading, string? body)
        => reading switch
        {
            EntityReading.Held => new EntityPresence(true, MonitoredIn(body)),
            EntityReading.NotHeld => new EntityPresence(false, false),
            _ => new EntityPresence(null, null),
        };

    // A refusal the answering seam established wins, for the reason Classify states.
    internal static MonitorRefusalKind Accepted(WhisparrResponse answered)
    {
        ArgumentNullException.ThrowIfNull(answered);

        return answered.Refusal is MonitorRefusalKind.None
            ? AcceptedStatus(answered.StatusCode)
            : answered.Refusal;
    }

    // A conflict is never read as "it already exists": the entity is read before the add, so a
    // conflict here is the instance declining, and the one measured cause is a value the add was
    // composed without.
    internal static MonitorRefusalKind AcceptedStatus(int statusCode)
        => statusCode is >= 200 and < 300
            ? MonitorRefusalKind.None
            : MonitorRefusalKind.InstanceRefused;

    // Absent or unreadable reads as not monitored: this paints a state in a browser, so an
    // unreadable answer claims less rather than more.
    internal static bool MonitoredIn(string? body)
        => AsObject(body) is { } entity
            && entity["monitored"] is JsonValue flag
            && flag.TryGetValue<bool>(out var monitored)
            && monitored;

    // The instance-side row id, the only identifier the editor resource takes. It exists only for
    // an entity the instance holds, so a caller refuses on an absent one rather than substituting.
    internal static int? EntityIdIn(string? body)
        => AsObject(body) is { } entity
            && entity["id"] is JsonValue named
            && named.TryGetValue<int>(out var entityId)
            && entityId > 0
                ? entityId
                : null;

    // Where the instance placed the entry, as its own answer names it. Null where the answer carried
    // none, which a refusal does.
    internal static string? PathIn(string? body)
        => AsObject(body) is { } entity
            && entity["path"] is JsonValue named
            && named.TryGetValue<string>(out var path)
            && !string.IsNullOrWhiteSpace(path)
                ? path
                : null;

    // Null means the answer named no root, which says nothing about where the instance has the
    // entity. A caller leaves it alone rather than correcting a root read from nothing.
    internal static string? RootFolderPathIn(string? body)
        => AsObject(body) is { } entity
            && entity["rootFolderPath"] is JsonValue named
            && named.TryGetValue<string>(out var root)
            && !string.IsNullOrWhiteSpace(root)
                ? root
                : null;

    // Null is not a scope. It says which one is in force is unknown, so a caller paints no state
    // rather than a default. An unmonitored entity answers null.
    internal static MonitorScope? ScopeIn(WhisparrEntityKind kind, bool monitored, string? body)
        => monitored && AsObject(body) is { } entity
            ? WhisparrPayloadReader.ScopeIn(kind, entity)
            : null;

    internal static JsonObject? AsObject(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
