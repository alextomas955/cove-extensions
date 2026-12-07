using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

/// <summary>
/// Reduces one list answer to the cards the caller asked about.
/// </summary>
/// <remarks>
/// Every reduction is keyed by the caller's own identifiers, so a whole catalogue reduces to at most
/// as many entries as were asked about and nothing here grows with the instance's holdings.
/// </remarks>
internal static class HeldCardProjector
{
    /// <summary>
    /// The rows of <paramref name="body"/> whose foreign identifier is one of <paramref name="asked"/>.
    /// </summary>
    /// <remarks>
    /// Matched without regard to case: an identifier is a hexadecimal uuid and each side stored its
    /// own spelling. A row is read off its foreign id, the identifier in the source the instance
    /// reads. A scene row also carries a stash id, which an instance reading ThePornDB fills with the
    /// scene's StashDB uuid or leaves empty, so it is never read. A movie or jav item is
    /// skipped: only a scene row answers for a scene card, and a studio or performer row carries no
    /// item type.
    /// </remarks>
    /// <returns>Null where the answer is not a list of rows at all.</returns>
    internal static IReadOnlyDictionary<string, WhisparrHeldCard>? ByForeignId(
        string? body, IReadOnlyCollection<string> asked)
    {
        ArgumentNullException.ThrowIfNull(asked);

        if (AsArray(body) is not { } rows)
        {
            return null;
        }

        var wanted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in asked)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                wanted[id] = id;
            }
        }

        var found = new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row is not JsonObject entry || !WhisparrPayloadReader.IsSceneOrUntyped(entry))
            {
                continue;
            }

            var named = Text(entry, "foreignId");
            if (named is { Length: > 0 } spelled && wanted.TryGetValue(spelled, out var asAsked))
            {
                found[asAsked] = new WhisparrHeldCard(Flag(entry, "monitored"), Flag(entry, "hasFile"));
            }
        }

        return found;
    }

    private static JsonArray? AsArray(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body) as JsonArray;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool? Flag(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;
}
