using System.Globalization;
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

    internal static bool? Flag(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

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
            || itemType is null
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
