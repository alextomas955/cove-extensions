using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

/// <summary>Reads an entity's scene rows out of the instance's works answer.</summary>
internal static class CatalogueSceneProjector
{
    /// <summary>The scene rows of a works answer, which lists one movie resource per item.</summary>
    /// <remarks>
    /// An entity's works list movie and jav items beside its scenes. Only a scene row is read.
    /// </remarks>
    /// <returns>Null where the answer is not a list of rows at all.</returns>
    internal static IReadOnlyList<WhisparrCatalogueScene>? Works(string? body)
    {
        if (AsArray(body) is not { } rows)
        {
            return null;
        }

        var scenes = new List<WhisparrCatalogueScene>(rows.Count);
        foreach (var row in rows)
        {
            if (row is not JsonObject entry || !WhisparrPayloadReader.IsSceneOrUntyped(entry))
            {
                continue;
            }

            // The stash id and the foreign id carry the same uuid, and which one a build fills in
            // varies, so a row missing both names no scene and is left out.
            var named = Text(entry, "stashId") ?? Text(entry, "foreignId");
            if (named is not { Length: > 0 } sceneId)
            {
                continue;
            }

            scenes.Add(new WhisparrCatalogueScene(
                sceneId,
                Text(entry, "title") ?? sceneId,
                DateOnlyIn(Text(entry, "releaseDate")),
                CoverIn(entry["images"]),
                Text(entry, "studioTitle"),
                Text(entry, "overview"),
                Performers(entry),
                Strings(entry["genres"]),
                Flag(entry, "monitored") ?? false,
                Flag(entry, "hasFile") ?? false,

                // The instance's own row id, where it holds one. A works listing carries a catalogue
                // item the instance may hold no entry for, and such a row carries none.
                Number(entry, "id")));
        }

        return scenes;
    }

    private static int Number(JsonObject row, string field)
        => row[field] is JsonValue value && value.TryGetValue<int>(out var number) && number > 0
            ? number
            : 0;

    private static List<WhisparrCataloguePerformer> Performers(JsonObject entry)
    {
        // Two parallel lists rather than one list of objects, so a row whose lengths disagree is read
        // as far as both reach.
        var ids = Strings(entry["performerForeignIds"]);
        var names = Strings(entry["performerNames"]);
        var performers = new List<WhisparrCataloguePerformer>(Math.Min(ids.Count, names.Count));
        for (var at = 0; at < ids.Count && at < names.Count; at++)
        {
            performers.Add(new WhisparrCataloguePerformer(ids[at], names[at], null));
        }

        return performers;
    }

    // The first image the row carries, whatever it is a cover of: a row that names its cover type
    // and one that does not are both answered here, and a scene with no image reads as none.
    private static string? CoverIn(JsonNode? images)
    {
        if (images is not JsonArray listed)
        {
            return null;
        }

        foreach (var image in listed)
        {
            if (image is JsonObject entry
                && (Text(entry, "remoteUrl") ?? Text(entry, "url")) is { Length: > 0 } address)
            {
                return address;
            }
        }

        return null;
    }

    // Kept as the date alone: the instance answers a timestamp, and a release is read by its date.
    private static string? DateOnlyIn(string? value)
        => value is { Length: >= 10 } dated ? dated[..10] : value;

    private static List<string> Strings(JsonNode? node)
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
