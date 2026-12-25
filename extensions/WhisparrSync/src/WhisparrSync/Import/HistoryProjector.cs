using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal enum HistoryProjectionOutcome
{
    Projected,

    Ignored,

    NoReadablePath,
}

internal sealed record HistoryReading(
    HistoryProjectionOutcome Outcome, ImportCandidate? Candidate);

// Pure. Every member is read defensively off the JSON and an absent member, or one of another type,
// reads as absent: the shape comes from parsing, not from a published contract.
// The history surface spells event types in camelCase where the webhook surface spells the same
// events in PascalCase. The two vocabularies are separate.
internal static class HistoryProjector
{
    // The history route's spelling. The webhook surface calls the same event Download.
    internal const string ImportedEventType = "downloadFolderImported";

    private const string RecordsMember = "records";

    // Null when the body is not a paged answer. The caller refuses on that rather than reading it
    // as an empty page, because an empty page ends a walk.
    internal static JsonArray? RecordsIn(string body)
        => WhisparrPayloadReader.ObjectIn(body)?[RecordsMember] as JsonArray;

    // Each record's instant in page order, or null when one cannot be read. A page with an undated
    // record is refused whole: a walk that stops at a stored instant cannot place it, and guessing
    // its position makes the walk stop early or replay. The list is one page long.
    internal static IReadOnlyList<DateTimeOffset>? InstantsIn(JsonArray records)
    {
        ArgumentNullException.ThrowIfNull(records);

        var instants = new List<DateTimeOffset>(records.Count);
        foreach (var record in records)
        {
            if (InstantOf(record as JsonObject) is not { } instant)
            {
                return null;
            }

            instants.Add(instant);
        }

        return instants;
    }

    // Each record's identifier in page order, read as text because the walk only compares one
    // against another and the rendered type is not documented. Null when a record carries none,
    // which places that page by its instants instead; an absent identifier is not a refusal. The
    // list is one page long.
    internal static IReadOnlyList<string>? IdsIn(JsonArray records)
    {
        ArgumentNullException.ThrowIfNull(records);

        var ids = new List<string>(records.Count);
        foreach (var record in records)
        {
            if (WhisparrPayloadReader.RenderedText(record as JsonObject, "id") is not { } id)
            {
                return null;
            }

            ids.Add(id);
        }

        return ids;
    }

    internal static HistoryReading Read(MetadataSource source, JsonObject? record)
    {
        if (record is null
            || WhisparrPayloadReader.RenderedText(record, "eventType") is not { } eventType)
        {
            return new HistoryReading(HistoryProjectionOutcome.Ignored, null);
        }

        if (!string.Equals(eventType, ImportedEventType, StringComparison.Ordinal))
        {
            return new HistoryReading(HistoryProjectionOutcome.Ignored, null);
        }

        // The instance records its feature movie and jav imports under this same event.
        if (record["movie"] is JsonObject item && !WhisparrPayloadReader.IsSceneOrUntyped(item))
        {
            return new HistoryReading(HistoryProjectionOutcome.Ignored, null);
        }

        var data = record["data"] as JsonObject;
        if (WhisparrPayloadReader.RenderedText(data, "importedPath")
            is not { } path)
        {
            return new HistoryReading(HistoryProjectionOutcome.NoReadablePath, null);
        }

        return new HistoryReading(
            HistoryProjectionOutcome.Projected,
            new ImportCandidate(
                source,
                path,
                null,
                // The embedded movie's foreign id, which is the identifier in whichever source the
                // instance reads. A record that embeds no entity is imported without an identifier
                // rather than refused.
                WhisparrPayloadReader.RemoteId(record["movie"] as JsonObject, "foreignId"))
            {
                RecordedSize = WhisparrPayloadReader.WholeNumber(data, "size"),
                RecordedAt = InstantOf(record),
            });
    }

    private static DateTimeOffset? InstantOf(JsonObject? record)
        => WhisparrPayloadReader.RenderedText(record, "date") is { } rendered
            && DateTimeOffset.TryParse(
                rendered,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var instant)
                ? instant
                : null;
}
