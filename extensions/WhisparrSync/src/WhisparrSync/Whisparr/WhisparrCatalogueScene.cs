using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

internal sealed record WhisparrCataloguePerformer(string ForeignId, string Name);

/// <summary>
/// <c>InstanceSceneId</c> is the id of Whisparr's own row, not the one the metadata source issued.
/// Null where Whisparr holds no entry for the scene. <c>SourceDeletedIt</c> is a scene Whisparr keeps
/// although its metadata source no longer has it. <c>StudioId</c> is the id the metadata source
/// issued. It can be null beside a <c>StudioName</c>.
/// </summary>
internal sealed record WhisparrCatalogueScene(
    string ProviderSceneId,
    string Title,
    string? ReleaseDate,
    string? CoverUrl,
    string? StudioId,
    string? StudioName,
    string? Description,
    IReadOnlyList<WhisparrCataloguePerformer> Performers,
    IReadOnlyList<string> Tags,
    bool Monitored,
    int? InstanceSceneId,
    bool SourceDeletedIt);

internal static class CatalogueSceneProjector
{
    /// <summary>
    /// Null where the row is not a scene. An entity's works list movie and jav items beside its
    /// scenes.
    /// </summary>
    internal static WhisparrCatalogueScene? Scene(JsonNode? row)
    {
        if (row is not JsonObject entry || ItemTypeOf(entry) is not WhisparrItemType.Scene)
        {
            return null;
        }

        // The identifier in the source Whisparr reads. The stash id is always the StashDB one, so
        // it is not a substitute.
        if (Text(entry, "foreignId") is not { Length: > 0 } sceneId)
        {
            return null;
        }

        return new WhisparrCatalogueScene(
            sceneId,
            Text(entry, "title") ?? sceneId,
            DateOnlyIn(Text(entry, "releaseDate")),
            CoverIn(entry["images"]),
            NonBlankText(entry, "studioForeignId"),
            Text(entry, "studioTitle"),
            Text(entry, "overview"),
            Performers(entry),
            Strings(entry["genres"]),
            Flag(entry, "monitored") ?? false,

            // Null for a catalogue item Whisparr holds no entry for.
            PositiveId(entry),
            Text(entry, "status") == "deleted");
    }

    private static List<WhisparrCataloguePerformer> Performers(JsonObject entry)
    {
        // Two parallel lists, so a row whose lengths disagree is read as far as both reach.
        var ids = Strings(entry["performerForeignIds"]);
        var names = Strings(entry["performerNames"]);
        var performers = new List<WhisparrCataloguePerformer>(Math.Min(ids.Count, names.Count));
        for (var at = 0; at < ids.Count && at < names.Count; at++)
        {
            performers.Add(new WhisparrCataloguePerformer(ids[at], names[at]));
        }

        return performers;
    }

    // The first image, whatever cover type it names.
    internal static string? CoverIn(JsonNode? images)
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

    // Whisparr answers a timestamp, and a release is read by its date.
    private static string? DateOnlyIn(string? value)
        => value is { Length: >= 10 } dated ? dated[..10] : value;
}
