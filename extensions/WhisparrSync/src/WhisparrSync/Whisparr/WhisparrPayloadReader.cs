using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

/// <summary>
/// Whisparr keeps scenes, feature movies and jav items in one catalogue, with one resource and one set
/// of routes.
/// </summary>
internal enum WhisparrItemType
{
    Scene,

    Movie,

    /// <summary>One this extension does not handle.</summary>
    Other,
}

internal static class WhisparrPayloadReader
{
    internal const string SceneItemType = "scene";

    private const string MovieItemType = "movie";

    // Null where the body is not a JSON array.
    internal static JsonArray? ArrayIn(string? body) => Parsed(body) as JsonArray;

    // Null where the body is not a JSON object.
    internal static JsonObject? ObjectIn(string? body) => Parsed(body) as JsonObject;

    // Each row is dropped before the next, so a list of any length costs one row. A row that is not
    // a JSON object is passed over. Raises JsonException where the answer is not a list or does not
    // reach its end.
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

    // What Whisparr says in an error answer: one message, or a list of what is wrong with the request.
    internal static string? SaidIn(string? body) => SaidIn(Parsed(body));

    internal static string? SaidIn(JsonNode? body)
        => body switch
        {
            JsonObject error => NonBlankText(error, "message"),
            JsonArray failures => failures
                .OfType<JsonObject>()
                .Select(failure => NonBlankText(failure, "errorMessage"))
                .FirstOrDefault(message => message is not null),
            _ => null,
        };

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

    internal static List<string> Strings(JsonNode? node)
    {
        if (node is not JsonArray listed)
        {
            return [];
        }

        var values = new List<string>(listed.Count);
        foreach (var item in listed)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var text)
                && text is { Length: > 0 })
            {
                values.Add(text);
            }
        }

        return values;
    }

    // Null where the member is absent or blank. A JSON number renders as its invariant text.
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

    // Null where the identifier is absent, zero or no whole number.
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

    // The monitored flag alone only makes Whisparr read an entity's catalogue. A studio or
    // performer whose whisparrMonitorNewItems is false wants nothing that arrives, so it is not
    // monitored. A scene row carries no such member, and absent means true. Null where the row
    // carries no monitored flag.
    internal static bool? Monitored(JsonObject row)
        => Flag(row, "monitored") is { } monitored
            ? monitored && Flag(row, "whisparrMonitorNewItems") != false
            : null;

    // Keyed without case, because each side stored its own spelling of a uuid. Each key maps to the
    // caller's spelling, which is what is answered.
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

    // A studio or performer row carries no item type. The webhook spells it in PascalCase and the API
    // in camelCase.
    internal static WhisparrItemType ItemTypeOf(JsonObject row)
        => Text(row, "itemType")?.ToLowerInvariant() switch
        {
            null or SceneItemType => WhisparrItemType.Scene,
            MovieItemType => WhisparrItemType.Movie,
            _ => WhisparrItemType.Other,
        };

    // Null for the number zero, which is an unset identifier. Taken as one, it would make every
    // unmatched scene the same scene.
    internal static string? RemoteId(JsonObject? owner, string member)
        => RenderedText(owner, member) is { } rendered && !IsZero(rendered) ? rendered : null;

    private static bool IsZero(string rendered)
        => long.TryParse(rendered, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number == 0;
}
