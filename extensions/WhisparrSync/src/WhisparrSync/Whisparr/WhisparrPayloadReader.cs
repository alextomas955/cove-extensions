using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

// What the instance sends, read where it sends it: which member of a payload names the scene's
// catalogue identifier, and which item type a row is.
internal static class WhisparrPayloadReader
{
    // The item type a scene row carries. The instance's catalogue also holds movie and jav items,
    // which share the scene resource and its routes.
    internal const string SceneItemType = "scene";

    // Null where the body is not a JSON array at all.
    internal static JsonArray? ArrayIn(string? body) => Parsed(body) as JsonArray;

    // Null where the body is not a JSON object at all.
    internal static JsonObject? ObjectIn(string? body) => Parsed(body) as JsonObject;

    // The rows of a list as the answer arrives, each dropped before the next, so a list of any length
    // costs one row. A row that is not a JSON object is passed over, and a member of another kind than
    // its reader expects reads as absent, so one odd row hides none of the others. Raises JsonException
    // where the answer is not a list or does not reach its end.
    internal static async IAsyncEnumerable<JsonObject> RowsIn(
        Stream answer, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var row in JsonSerializer
            .DeserializeAsyncEnumerable<JsonNode>(answer, cancellationToken: ct)
            .ConfigureAwait(false))
        {
            if (row is JsonObject entry)
            {
                yield return entry;
            }
        }
    }

    private static JsonNode? Parsed(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A member of any other JSON kind reads as absent.
    internal static string? Text(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal static string? NonBlankText(JsonObject? row, string field)
        => row is not null && Text(row, field) is { } text && !string.IsNullOrWhiteSpace(text) ? text : null;

    // Null where the member is absent or blank. A JSON number renders as its invariant text, so a
    // body spelling one as a number and another as a string reaches the caller in one form.
    internal static string? RenderedText(JsonObject? parent, string member)
    {
        if (parent?[member] is not JsonValue value)
        {
            return null;
        }

        var rendered = value.TryGetValue<string>(out var text) ? text : value.ToString();
        return string.IsNullOrWhiteSpace(rendered) ? null : rendered;
    }

    // Null where the member is absent or is no whole number. History spells a size as text and the
    // webhook as a number.
    internal static long? WholeNumber(JsonObject? parent, string member)
        => long.TryParse(
            RenderedText(parent, member), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number
                : null;

    // Null where the row carries no identifier: absent, zero, or no whole number. The instance numbers
    // its rows, so an identifier spelled as text is none of its own.
    internal static int? PositiveId(JsonObject row, string member = "id")
        => row[member] is JsonValue value && value.TryGetValue<int>(out var id) && id > 0 ? id : null;

    // Null where the member is absent or is no date. One with no offset is in UTC.
    internal static DateTimeOffset? Instant(JsonObject? parent, string member)
        => DateTimeOffset.TryParse(
            RenderedText(parent, member),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var instant)
                ? instant
                : null;

    internal static bool? Flag(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    // The monitored flag alone only makes the instance sync an entity's catalogue. A studio or
    // performer whose whisparrMonitorNewItems is false wants nothing that arrives, which is what a
    // Track only add holds, so it is not monitored. A scene row carries no such member, and an absent
    // member is the instance's default, true. Null where the row carries no monitored flag.
    internal static bool? Monitored(JsonObject row)
        => Flag(row, "monitored") is { } monitored
            ? monitored && Flag(row, "whisparrMonitorNewItems") != false
            : null;

    // Keyed without regard to case: an identifier is a hexadecimal uuid and each side stored its own
    // spelling. Each key maps to the caller's spelling, which is what is answered back.
    internal static Dictionary<string, string> CallerSpellings(IEnumerable<string> ids)
    {
        var spellings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                spellings[id] = id;
            }
        }

        return spellings;
    }

    // A row naming no item type is kept: a studio or performer row carries none.
    internal static bool IsSceneOrUntyped(JsonObject row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["itemType"] is not JsonValue typed
            || !typed.TryGetValue<string>(out var itemType)
            || itemType.Equals(SceneItemType, StringComparison.OrdinalIgnoreCase);
    }

    // The scene identifier an import names under member, read the same way from the webhook and
    // from history. An identifier rendered as the number zero is unset. Taken as an identifier it
    // would make every unmatched scene the same scene, and an arrival carrying it would then
    // re-point onto whichever item was stamped with it first.
    internal static string? RemoteId(JsonObject? owner, string member)
        => RenderedText(owner, member) is { } rendered && !IsZero(rendered) ? rendered : null;

    private static bool IsZero(string rendered)
        => long.TryParse(rendered, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number == 0;
}
