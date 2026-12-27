using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>One record of an instance's history.</summary>
/// <remarks>Import is null for a record of anything but an import of a scene.</remarks>
internal sealed record HistoryRecord(DateTimeOffset At, long Id, HistoryImport? Import);

/// <summary>What a record says about the file the instance imported.</summary>
/// <remarks>
/// Path is null where the record carries no readable one. RemoteId is the identifier in whichever
/// source the instance reads, and is null for a file the instance never matched.
/// </remarks>
internal sealed record HistoryImport(string? Path, string? RemoteId, long? Size);

// The history surface spells event types in camelCase where the webhook surface spells the same
// events in PascalCase. The two vocabularies are separate.
internal static class HistoryProjector
{
    // The history route's spelling. The webhook surface calls the same event Download.
    internal const string ImportedEventType = "downloadFolderImported";

    // Null where the body is no page of records, which is not an empty page: an empty page ends a
    // walk. A page with a record that has no date or no id is refused whole: a walk stops at a stored
    // instant and places one page against another by the ids, so a guess makes it stop early or replay.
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
        // The instance records its feature movie and jav imports under this same event.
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
