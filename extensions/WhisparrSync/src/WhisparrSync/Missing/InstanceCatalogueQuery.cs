using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

internal sealed record InstanceCataloguePage(
    IReadOnlyList<WhisparrCatalogueScene> Scenes,
    int CatalogueSize,
    int MonitoredCount);

/// <summary>
/// Turns the scenes Whisparr lists for one entity into the page the user asked for, with no
/// request. The list is bounded by one entity's catalogue, never by the library.
/// </summary>
internal static class InstanceCatalogueQuery
{
    internal const string OldestFirst = "release-asc";
    internal const string TitleAscending = "title-asc";
    internal const string TitleDescending = "title-desc";

    internal const string StudioFacet = "studio";

    // Between the ids of the studios with one name, which the menu offers as one value.
    private const char StudioSeparator = ',';

    internal const string PerformerFacet = "performer";

    internal const string TagFacet = "tag";

    internal const string YearFacet = "year";

    internal const string StatusFacet = "status";

    internal const string MonitoredStatus = "monitored";
    internal const string UnmonitoredStatus = "unmonitored";
    internal const string ExcludedStatus = "excluded";

    internal static bool AsksForExcluded(IReadOnlyDictionary<string, string> filters)
        => filters.GetValueOrDefault(StatusFacet) == ExcludedStatus;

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

        return new InstanceCataloguePage(taken, size, narrowed.Count(scene => scene.Monitored));
    }

    /// <summary>
    /// The facet menus the scenes in <paramref name="shown"/> fill, and the status menu over the
    /// whole set. A facet with no value is left out.
    /// </summary>
    /// <param name="catalogue">
    /// Every scene that Whisparr lists for the entity. It names the studio in <paramref name="filters"/>
    /// after its last scene left the list, and gives the ids of all the studios with one name.
    /// </param>
    internal static IReadOnlyList<MissingFacetMenu> FacetsOf(
        IReadOnlyList<WhisparrCatalogueScene> shown,
        IReadOnlyList<WhisparrCatalogueScene> remaining,
        int excluded,
        IReadOnlyList<WhisparrCatalogueScene> catalogue,
        IReadOnlyDictionary<string, string> filters)
    {
        var performers = new Dictionary<string, string>(StringComparer.Ordinal);
        var tags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var years = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var scene in shown)
        {
            foreach (var performer in scene.Performers)
            {
                performers.TryAdd(performer.ForeignId, performer.Name);
            }

            foreach (var tag in scene.Tags)
            {
                tags.Add(tag);
            }

            if (YearOf(scene) is { } year)
            {
                years.Add(year);
            }
        }

        var menus = new List<MissingFacetMenu>(5);
        var statuses = StatusesOf(remaining, excluded);
        if (statuses.Count > 0)
        {
            menus.Add(new MissingFacetMenu(StatusFacet, "Status", statuses));
        }

        var studios = StudiosOf(shown, catalogue, StudiosIn(filters));
        if (studios.Length > 0)
        {
            menus.Add(new MissingFacetMenu(StudioFacet, "Studio", studios));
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

        if (years.Count > 0)
        {
            var newestFirst = years.Reverse().Select(year => new MissingFacetValue(year, year)).ToArray();
            menus.Add(new MissingFacetMenu(YearFacet, "Year", newestFirst));
        }

        return menus;
    }

    // A studio that every listed scene has narrows nothing, so it is offered only while it is chosen.
    private static MissingFacetValue[] StudiosOf(
        IReadOnlyList<WhisparrCatalogueScene> shown,
        IReadOnlyList<WhisparrCatalogueScene> catalogue,
        string[] chosen)
    {
        var studios = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var scene in catalogue)
        {
            if (scene.StudioId is { } studio)
            {
                studios.TryAdd(studio, string.IsNullOrWhiteSpace(scene.StudioName) ? studio : scene.StudioName);
            }
        }

        // A name covers every studio that has it, also one whose scenes are all in the other list: the
        // user can change the status and keep the studio. The ids are in one order, so a link to a name
        // stays the same.
        var named = shown.Select(scene => scene.StudioId).Concat(chosen).ToHashSet(StringComparer.Ordinal);
        MissingFacetValue[] offered =
        [
            .. studios
                .GroupBy(entry => entry.Value, entry => entry.Key, StringComparer.Ordinal)
                .Where(sameName => sameName.Any(named.Contains))
                .OrderBy(sameName => sameName.Key, StringComparer.OrdinalIgnoreCase)
                .Select(sameName => new MissingFacetValue(
                    string.Join(StudioSeparator, sameName.Order(StringComparer.Ordinal)), sameName.Key)),
        ];
        return chosen.Length > 0 || offered.Length > 1 || shown.Any(scene => scene.StudioId is null)
            ? offered
            : [];
    }

    private static string[] StudiosIn(IReadOnlyDictionary<string, string> filters)
        => filters.GetValueOrDefault(StudioFacet)?.Split(StudioSeparator, StringSplitOptions.RemoveEmptyEntries) ?? [];

    // A state every remaining scene is in narrows nothing, so the two are offered together or not
    // at all.
    private static List<MissingFacetValue> StatusesOf(
        IReadOnlyList<WhisparrCatalogueScene> remaining, int excluded)
    {
        var statuses = new List<MissingFacetValue>(3);
        if (remaining.Any(scene => scene.Monitored) && remaining.Any(scene => !scene.Monitored))
        {
            statuses.Add(new MissingFacetValue(MonitoredStatus, "Monitored"));
            statuses.Add(new MissingFacetValue(UnmonitoredStatus, "Unmonitored"));
        }

        if (excluded > 0)
        {
            statuses.Add(new MissingFacetValue(ExcludedStatus, "Excluded"));
        }

        return statuses;
    }

    private static List<WhisparrCatalogueScene> Narrowed(
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        string? titleSearch,
        IReadOnlyDictionary<string, string> filters)
    {
        var needle = titleSearch?.Trim();
        var studios = StudiosIn(filters);
        filters.TryGetValue(PerformerFacet, out var performer);
        filters.TryGetValue(TagFacet, out var tag);
        filters.TryGetValue(YearFacet, out var year);
        filters.TryGetValue(StatusFacet, out var status);

        var kept = new List<WhisparrCatalogueScene>(scenes.Count);
        foreach (var scene in scenes)
        {
            if (needle is { Length: > 0 }
                && !scene.Title.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (tag is { Length: > 0 }
                && !scene.Tags.Any(
                    named => string.Equals(named, tag, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (year is { Length: > 0 } && YearOf(scene) != year)
            {
                continue;
            }

            if (!IsFrom(scene, studios) || !Credits(scene, performer) || !IsInStatus(scene, status))
            {
                continue;
            }

            kept.Add(scene);
        }

        return kept;
    }

    private static bool IsFrom(WhisparrCatalogueScene scene, string[] studios)
        => studios.Length == 0 || studios.Contains(scene.StudioId);

    private static bool Credits(WhisparrCatalogueScene scene, string? performer)
        => performer is not { Length: > 0 }
            || scene.Performers.Any(
                named => string.Equals(named.ForeignId, performer, StringComparison.Ordinal));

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

    internal static DateOnly? DateOf(WhisparrCatalogueScene scene)
        => DateOnly.TryParse(
            scene.ReleaseDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static string? YearOf(WhisparrCatalogueScene scene)
        => DateOf(scene)?.ToString("yyyy", CultureInfo.InvariantCulture);
}
