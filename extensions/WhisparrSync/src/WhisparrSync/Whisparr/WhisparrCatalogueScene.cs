using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>One performer an instance names on a catalogue scene.</summary>
internal sealed record WhisparrCataloguePerformer(string ForeignId, string Name);

/// <summary>One scene of an entity's catalogue, as the connected instance holds it.</summary>
/// <remarks>
/// InstanceSceneId is the id the instance addresses its own row by, which is not the number the
/// metadata source issued. Null where the instance holds no entry for the scene.
/// </remarks>
internal sealed record WhisparrCatalogueScene(
    string ProviderSceneId,
    string Title,
    string? ReleaseDate,
    string? CoverUrl,
    string? StudioName,
    string? Description,
    IReadOnlyList<WhisparrCataloguePerformer> Performers,
    IReadOnlyList<string> Tags,
    bool Monitored,
    int? InstanceSceneId);

/// <summary>Reads an entity's scene rows out of the instance's works answer.</summary>
internal static class CatalogueSceneProjector
{
    /// <summary>One row of a works answer, which lists one movie resource per item.</summary>
    /// <remarks>
    /// An entity's works list movie and jav items beside its scenes. Only a scene row is read.
    /// </remarks>
    /// <returns>Null where the row is not a scene the instance names.</returns>
    internal static WhisparrCatalogueScene? Scene(JsonNode? row)
    {
        if (row is not JsonObject entry || !IsSceneOrUntyped(entry))
        {
            return null;
        }

        // The foreign id is the identifier in the source the instance reads. The stash id is the
        // StashDB one whatever that source is, so a row missing a foreign id names no scene.
        if (Text(entry, "foreignId") is not { Length: > 0 } sceneId)
        {
            return null;
        }

        return new WhisparrCatalogueScene(
            sceneId,
            Text(entry, "title") ?? sceneId,
            DateOnlyIn(Text(entry, "releaseDate")),
            CoverIn(entry["images"]),
            Text(entry, "studioTitle"),
            Text(entry, "overview"),
            Performers(entry),
            Strings(entry["genres"]),
            Flag(entry, "monitored") ?? false,

            // The instance's own row id, where it holds one. A works listing carries a catalogue
            // item the instance may hold no entry for, and such a row carries none.
            PositiveId(entry));
    }

    private static List<WhisparrCataloguePerformer> Performers(JsonObject entry)
    {
        // Two parallel lists rather than one list of objects, so a row whose lengths disagree is read
        // as far as both reach.
        var ids = Strings(entry["performerForeignIds"]);
        var names = Strings(entry["performerNames"]);
        var performers = new List<WhisparrCataloguePerformer>(Math.Min(ids.Count, names.Count));
        for (var at = 0; at < ids.Count && at < names.Count; at++)
        {
            performers.Add(new WhisparrCataloguePerformer(ids[at], names[at]));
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
}
