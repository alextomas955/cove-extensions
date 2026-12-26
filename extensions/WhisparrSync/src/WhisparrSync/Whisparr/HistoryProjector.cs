using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>One page of an instance's history, in the order the instance answered it.</summary>
/// <remarks>
/// Ids are what a walk compares one page against another by. Null where a record carries none, which
/// places that page by its instants instead.
/// </remarks>
internal sealed record HistoryPage(IReadOnlyList<HistoryRecord> Records, IReadOnlyList<long>? Ids);

/// <summary>One record of an instance's history.</summary>
/// <remarks>Import is null for a record of anything but an import of a scene.</remarks>
internal sealed record HistoryRecord(DateTimeOffset At, long? Id, HistoryImport? Import);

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
    // walk. A page with an undated record is refused whole: a walk that stops at a stored instant
    // cannot place it, and guessing its position makes the walk stop early or replay.
    internal static HistoryPage? PageIn(string body)
    {
        if (ObjectIn(body)?["records"] is not JsonArray rows)
        {
            return null;
        }

        var records = new List<HistoryRecord>(rows.Count);
        foreach (var row in rows)
        {
            if (row is not JsonObject record || Instant(record, "date") is not { } at)
            {
                return null;
            }

            records.Add(new HistoryRecord(at, WholeNumber(record, "id"), ImportIn(record)));
        }

        List<long> ids = [.. records.Select(record => record.Id).OfType<long>()];
        return new HistoryPage(records, ids.Count == records.Count ? ids : null);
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
