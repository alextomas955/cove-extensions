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

    // Absent or unreadable reads as not monitored: this paints a state in a browser, so an
    // unreadable answer claims less rather than more. A tracked entity, with the flag set and new
    // items unwanted, reads as not monitored too.
    internal static bool MonitoredIn(string? body)
        => WhisparrPayloadReader.ObjectIn(body) is { } entity
            && WhisparrPayloadReader.Monitored(entity) == true;

    // The instance syncs a catalogue only for an entity whose own monitored flag is set, whatever it
    // then wants of what arrives. Null where the answer carried no flag.
    internal static bool? ReadsCatalogueIn(string? body)
        => WhisparrPayloadReader.ObjectIn(body) is { } entity
            ? WhisparrPayloadReader.Flag(entity, "monitored")
            : null;

    // The instance-side row id, the only identifier the editor resource takes. It exists only for
    // an entity the instance holds, so a caller refuses on an absent one rather than substituting.
    internal static int? EntityIdIn(string? body)
        => WhisparrPayloadReader.ObjectIn(body) is { } entity
            && entity["id"] is JsonValue named
            && named.TryGetValue<int>(out var entityId)
            && entityId > 0
                ? entityId
                : null;

    // Where the instance placed the entry, as its own answer names it. Null where the answer carried
    // none, which a refusal does.
    internal static string? PathIn(string? body)
        => WhisparrPayloadReader.ObjectIn(body) is { } entity
            && entity["path"] is JsonValue named
            && named.TryGetValue<string>(out var path)
            && !string.IsNullOrWhiteSpace(path)
                ? path
                : null;

    // Null is not a scope. It says which one is in force is unknown, so a caller paints no state
    // rather than a default. An unmonitored entity answers null, and so does a performer: this
    // product sets no date gate on one.
    //
    // The gate's presence is the whole reading. The value is never read and never compared against
    // a clock: what a scope covers on either side of that date is the instance's to decide. An
    // absent gate is the wider scope.
    internal static MonitorScope? ScopeIn(WhisparrEntityKind kind, bool monitored, string? body)
    {
        if (!monitored
            || kind != WhisparrEntityKind.Studio
            || WhisparrPayloadReader.ObjectIn(body) is not { } entity)
        {
            return null;
        }

        return entity["afterDate"] is null ? MonitorScope.AllScenes : MonitorScope.FutureScenes;
    }
}
