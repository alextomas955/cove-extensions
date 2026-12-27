using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary><c>Import</c> is null for a record of anything but an import of a scene.</summary>
internal sealed record HistoryRecord(DateTimeOffset At, long Id, HistoryImport? Import);

/// <summary>
/// <c>Path</c> is null where the record carries no readable one. <c>RemoteId</c> is null for a file
/// Whisparr never matched.
/// </summary>
internal sealed record HistoryImport(string? Path, string? RemoteId, long? Size);

// History spells event types in camelCase. The webhook spells the same events in PascalCase.
internal static class HistoryProjector
{
    // The webhook calls the same event Download.
    internal const string ImportedEventType = "downloadFolderImported";

    // Null where the body is no page of records. An empty page ends a walk, so the two must not be
    // confused. A page with a record that has no date or no id is refused whole, because a walk
    // stops and places pages by both.
    internal static IReadOnlyList<HistoryRecord>? PageIn(string body)
    {
        if (ObjectIn(body)?["records"] is not JsonArray rows)
        {
            return null;
        }

        var records = new List<HistoryRecord>(rows.Count);
        foreach (var row in rows)
        {
            if (row is not JsonObject record
                || Instant(record, "date") is not { } at
                || WholeNumber(record, "id") is not { } id)
            {
                return null;
            }

            records.Add(new HistoryRecord(at, id, ImportIn(record)));
        }

        return records;
    }

    private static HistoryImport? ImportIn(JsonObject record)
    {
        // Whisparr records its feature movie and jav imports under this same event.
        var movie = record["movie"] as JsonObject;
        if (RenderedText(record, "eventType") != ImportedEventType || (movie is not null && !IsSceneOrUntyped(movie)))
        {
            return null;
        }

        var data = record["data"] as JsonObject;
        return new HistoryImport(
            RenderedText(data, "importedPath"), RemoteId(movie, "foreignId"), WholeNumber(data, "size"));
    }
}
