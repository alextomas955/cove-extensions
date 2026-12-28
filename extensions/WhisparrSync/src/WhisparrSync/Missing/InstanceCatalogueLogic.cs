using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

internal sealed record InstanceCataloguePage(
    IReadOnlyList<WhisparrCatalogueScene> Scenes,
    int CatalogueSize);

/// <summary>
/// Turns the scenes Whisparr lists for one entity into the page the user asked for, with no
/// request. The list is bounded by one entity's catalogue, never by the library.
/// </summary>
internal static class InstanceCatalogueLogic
{
    internal const string OldestFirst = "release-asc";
    internal const string TitleAscending = "title-asc";
    internal const string TitleDescending = "title-desc";

    internal const string PerformerFacet = "performer";

    internal const string TagFacet = "tag";

    internal const string StatusFacet = "status";

    internal const string MonitoredStatus = "monitored";
    internal const string UnmonitoredStatus = "unmonitored";

    internal static List<WhisparrCatalogueScene> NarrowedInOrder(
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        string? sort,
        string? titleSearch,
        IReadOnlyDictionary<string, string> filters)
        => Ordered(Narrowed(scenes, titleSearch, filters), sort);

    internal static InstanceCataloguePage PageOf(
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        int page,
        int perPage,
        string? sort,
        string? titleSearch,
        IReadOnlyDictionary<string, string> filters)
    {
        var narrowed = NarrowedInOrder(scenes, sort, titleSearch, filters);
        var size = narrowed.Count;

        // Counted from one. A page past the end answers empty and not the last page again, which
        // would repeat scenes the user has already acted on.
        var bounded = Math.Max(1, perPage);
        var at = Math.Max(1, page);
        var skipped = (at - 1L) * bounded;

        var taken = skipped >= size
            ? []
            : narrowed.Skip((int)skipped).Take(bounded).ToArray();

        return new InstanceCataloguePage(taken, size);
    }

    /// <summary>
    /// The facet menus this catalogue fills. A facet it carries no value for is left out, and the
    /// status menu is offered only where it holds scenes of both states.
    /// </summary>
    internal static IReadOnlyList<MissingFacetMenu> FacetsOf(
        IReadOnlyList<WhisparrCatalogueScene> scenes)
    {
        var performers = new Dictionary<string, string>(StringComparer.Ordinal);
        var tags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var monitored = 0;
        foreach (var scene in scenes)
        {
            if (scene.Monitored)
            {
                monitored++;
            }

            foreach (var performer in scene.Performers)
            {
                performers.TryAdd(performer.ForeignId, performer.Name);
            }

            foreach (var tag in scene.Tags)
            {
                tags.Add(tag);
            }
        }

        var menus = new List<MissingFacetMenu>(3);
        if (monitored > 0 && monitored < scenes.Count)
        {
            menus.Add(new MissingFacetMenu(
                StatusFacet,
                "Status",
                [
                    new MissingFacetValue(MonitoredStatus, "Monitored"),
                    new MissingFacetValue(UnmonitoredStatus, "Unmonitored"),
                ]));
        }

        if (performers.Count > 0)
        {
            var values = performers
                .OrderBy(entry => entry.Value, StringComparer.OrdinalIgnoreCase)
                .Select(entry => new MissingFacetValue(entry.Key, entry.Value))
                .ToArray();
            menus.Add(new MissingFacetMenu(PerformerFacet, "Performer", values));
        }

        if (tags.Count > 0)
        {
            var values = tags.Select(tag => new MissingFacetValue(tag, tag)).ToArray();
            menus.Add(new MissingFacetMenu(TagFacet, "Tag", values));
        }

        return menus;
    }

    private static List<WhisparrCatalogueScene> Narrowed(
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        string? titleSearch,
        IReadOnlyDictionary<string, string> filters)
    {
        var needle = titleSearch?.Trim();
        filters.TryGetValue(PerformerFacet, out var performer);
        filters.TryGetValue(TagFacet, out var tag);
        filters.TryGetValue(StatusFacet, out var status);

        var kept = new List<WhisparrCatalogueScene>(scenes.Count);
        foreach (var scene in scenes)
        {
            if (needle is { Length: > 0 }
                && !scene.Title.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (performer is { Length: > 0 }
                && !scene.Performers.Any(
                    named => string.Equals(named.ForeignId, performer, StringComparison.Ordinal)))
            {
                continue;
            }

            if (tag is { Length: > 0 }
                && !scene.Tags.Any(
                    named => string.Equals(named, tag, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (!IsInStatus(scene, status))
            {
                continue;
            }

            kept.Add(scene);
        }

        return kept;
    }

    private static bool IsInStatus(WhisparrCatalogueScene scene, string? status)
        => status is not { Length: > 0 }
            || string.Equals(
                status,
                scene.Monitored ? MonitoredStatus : UnmonitoredStatus,
                StringComparison.Ordinal);

    // An undated scene sorts last under both date orders, so it never leads a page.
    private static List<WhisparrCatalogueScene> Ordered(
        List<WhisparrCatalogueScene> scenes, string? sort)
        => sort switch
        {
            OldestFirst =>
            [
                .. scenes
                    .OrderBy(scene => DateOf(scene) is null)
                    .ThenBy(scene => DateOf(scene))
                    .ThenBy(scene => scene.Title, StringComparer.OrdinalIgnoreCase),
            ],
            TitleAscending =>
            [
                .. scenes.OrderBy(scene => scene.Title, StringComparer.OrdinalIgnoreCase),
            ],
            TitleDescending =>
            [
                .. scenes.OrderByDescending(scene => scene.Title, StringComparer.OrdinalIgnoreCase),
            ],
            _ =>
            [
                .. scenes
                    .OrderBy(scene => DateOf(scene) is null)
                    .ThenByDescending(scene => DateOf(scene))
                    .ThenBy(scene => scene.Title, StringComparer.OrdinalIgnoreCase),
            ],
        };

    private static DateOnly? DateOf(WhisparrCatalogueScene scene)
        => DateOnly.TryParse(
            scene.ReleaseDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
}
