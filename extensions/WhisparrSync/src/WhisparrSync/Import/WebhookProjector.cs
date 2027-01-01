using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

internal enum WebhookProjectionOutcome
{
    Projected,

    Ignored,

    /// <summary>The body was not a JSON object, or named no event type.</summary>
    Unreadable,

    /// <summary>
    /// An event this extension handles, with no path it could read. Not an ignore, which would hide
    /// a shape this extension does not understand.
    /// </summary>
    NoReadablePath,
}

// The candidate is present only on Projected.
internal sealed record WebhookReading(
    WebhookProjectionOutcome Outcome,
    string? EventType,
    ImportCandidate? Candidate);

// The body is an anonymous caller's, so a member that is absent or of another type reads as absent.
// A delivery read with no source carries no identifier.
internal static class WebhookProjector
{
    // As the body spells it. The trigger flag that subscribes to it is spelled onDownload. An
    // upgrade arrives as this event with isUpgrade set.
    internal const string DownloadEventType = "Download";

    internal static WebhookReading Read(MetadataSource? source, JsonObject? body)
    {
        if (body is null
            || WhisparrPayloadReader.RenderedText(body, "eventType") is not { } eventType)
        {
            return new WebhookReading(WebhookProjectionOutcome.Unreadable, null, null);
        }

        if (!string.Equals(eventType, DownloadEventType, StringComparison.Ordinal))
        {
            return new WebhookReading(WebhookProjectionOutcome.Ignored, eventType, null);
        }

        // Whisparr delivers every item type through this same event. A movie without an id is left to
        // the history, which says more about it.
        var item = ObjectAt(body, "movie");
        var type = item is null ? WhisparrItemType.Scene : WhisparrPayloadReader.ItemTypeOf(item);
        var movie = type is WhisparrItemType.Movie ? WhisparrMovie.FromDelivery(item!) : null;
        if (type is not WhisparrItemType.Scene && movie is null)
        {
            return new WebhookReading(WebhookProjectionOutcome.Ignored, eventType, null);
        }

        var file = ObjectAt(body, "movieFile");
        if (file is null || WhisparrPayloadReader.RenderedText(file, "path") is not { } path)
        {
            return new WebhookReading(WebhookProjectionOutcome.NoReadablePath, eventType, null);
        }

        return new WebhookReading(
            WebhookProjectionOutcome.Projected,
            eventType,
            new ImportCandidate(
                source,
                path,
                WhisparrPayloadReader.WholeNumber(file, "size"),
                source is { } read && movie is null ? RemoteId(body, read) : null)
            {
                Movie = movie,
                IsInPlace = WhisparrPayloadReader.RenderedText(body, "downloadId") is null,
                RecordedAt = WhisparrPayloadReader.Instant(file, "dateAdded"),
                Deleted = body["deletedFiles"] is JsonArray deleted
                    ? [.. deleted.OfType<JsonObject>()
                        .Select(row => WhisparrPayloadReader.RenderedText(row, "path"))
                        .OfType<string>()]
                    : [],
            });
    }

    // The webhook's movie carries no foreign id. It names the scene under the member of the source
    // Whisparr reads.
    private static string? RemoteId(JsonObject body, MetadataSource source)
        => WhisparrPayloadReader.RemoteId(
            body["movie"] as JsonObject,
            source == MetadataSource.ThePornDb ? "tpdbId" : "stashId");

    private static JsonObject? ObjectAt(JsonObject? parent, string name)
        => parent?[name] as JsonObject;
}
