using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Renamer.Planner;
using static Renamer.Planner.PathOps;

namespace Renamer.Options;

/// <summary>The one-time conversions of stored options into the shape <see cref="RenamerOptions"/> has.</summary>
/// <remarks>
/// They work on the raw JSON because an old blob does not bind to the current model. The options store
/// answers a failed bind with defaults, so a typed conversion would save defaults over the user's
/// settings. A key this class does not know is carried through unchanged.
/// </remarks>
public static class OptionsMigration
{
    public const string SchemaKey = "options.schema";

    /// <remarks>
    /// Delete a conversion only when no install can still hold the shape it recognizes. An unconverted blob
    /// does not bind, and the user then loses every setting.
    /// </remarks>
    public const string CurrentSchema = "5";

    private const string PerformersGroup = "Performers";
    private const string TagsGroup = "Tags";
    private const string LegacyWhitelist = "Whitelist";
    private const string LegacyBlacklist = "Blacklist";
    private const string WhitelistIds = "WhitelistIds";
    private const string BlacklistIds = "BlacklistIds";
    private const string LegacyExcludeTags = "ExcludeTags";
    private const string ExcludeTagIds = "ExcludeTagIds";
    private const string TagDestinations = "TagDestinations";
    private const string StudioDestinations = "StudioDestinations";
    private const string PathDestinations = "PathDestinations";
    private const string UnorganizedDestination = "UnorganizedDestination";
    private const string FolderTemplate = "FolderTemplate";
    private const string PathRuleDest = "Dest";
    private const string SortMember = "Sort";
    private const string NameSort = "NameAsc";

    // RenamerOptions.JsonOptions stores the member name and not the camelCase wire spelling, but reads
    // both, so the match ignores case.
    private const string DroppedSort = "FavoriteFirst";

    private const string KindsMap = "Kinds";
    private const string DroppedKind = "Gallery";

    public sealed record SortConversion(string Json, IReadOnlyList<string> Groups);

    /// <summary>
    /// Rewrites a sort <see cref="SortOrder"/> no longer declares to <see cref="SortOrder.NameAsc"/>.
    /// </summary>
    /// <remarks>One undeclared enum value makes the whole blob fail to bind.</remarks>
    public static SortConversion ConvertDroppedSorts(string? json)
    {
        var root = TryParse(json);
        if (root is null)
        {
            return new SortConversion(json ?? string.Empty, []);
        }

        var groups = new List<string>();
        foreach (string group in new[] { PerformersGroup, TagsGroup })
        {
            if (Group(root, group) is not { } node
                || PropertyName(node, SortMember) is not { } sortKey
                || StringOf(node[sortKey]) is not { } stored
                || !string.Equals(stored, DroppedSort, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            node[sortKey] = JsonValue.Create(NameSort);
            groups.Add(group);
        }

        return groups.Count == 0
            ? new SortConversion(json ?? string.Empty, [])
            : new SortConversion(root.ToJsonString(), groups);
    }

    /// <summary>Removes the settings of a kind <see cref="RenamerFileKind"/> no longer declares.</summary>
    public static string RemoveDroppedKind(string json)
    {
        var root = TryParse(json);
        if (Group(root, KindsMap) is not { } kinds || PropertyName(kinds, DroppedKind) is not { } key)
        {
            return json;
        }

        kinds.Remove(key);
        return root!.ToJsonString();
    }

    /// <summary>The stored names that still have to be resolved to ids.</summary>
    /// <remarks>
    /// Built from the names and not from the presence of an old key: older versions stored empty lists for
    /// settings nobody touched. Counting those as work would make the conversion wait forever for rows in a
    /// table the user has no entries in.
    /// </remarks>
    public readonly record struct LegacyNames(IReadOnlyList<string> Tags, IReadOnlyList<string> Performers)
    {
        public bool Any => Tags.Count > 0 || Performers.Count > 0;
    }

    /// <summary>
    /// A stored name that matched several entities differing only by case. The rule applied to all of them
    /// before and now applies to one.
    /// </summary>
    public sealed record CaseCollapse(string Name, int MatchedId, IReadOnlyList<int> AlsoMatchedIds);

    /// <summary>A rule dropped because an earlier key already routes the same id.</summary>
    public sealed record DiscardedDestination(string Key, int Id, string ClaimedBy);

    public sealed record Conversion(
        string Json,
        IReadOnlyList<string> DroppedNames,
        IReadOnlyList<CaseCollapse> CaseCollapses,
        IReadOnlyList<DiscardedDestination> DiscardedDestinations);

    public static LegacyNames Scan(string? json)
    {
        var root = TryParse(json);
        if (root is null)
        {
            return new LegacyNames([], []);
        }

        var tags = new List<string>();
        Collect(tags, NamesIn(root, LegacyExcludeTags));
        Collect(tags, NamesIn(Group(root, TagsGroup), LegacyWhitelist));
        Collect(tags, NamesIn(Group(root, TagsGroup), LegacyBlacklist));
        Collect(tags, KeysIn(root, TagDestinations).Where(k => !IsId(k)));

        var performers = new List<string>();
        Collect(performers, NamesIn(Group(root, PerformersGroup), LegacyWhitelist));
        Collect(performers, NamesIn(Group(root, PerformersGroup), LegacyBlacklist));

        return new LegacyNames(Distinct(tags), Distinct(performers));
    }

    /// <summary>Rewrites every rule stored by name to the id it resolves to, and drops one that matches nothing.</summary>
    /// <remarks>
    /// Takes rows and not a name-to-id map, because a case-insensitive map would already have lost the
    /// duplicates that <see cref="CaseCollapse"/> reports.
    /// </remarks>
    public static Conversion Convert(
        string? json,
        IReadOnlyList<(int Id, string Name)> tags,
        IReadOnlyList<(int Id, string Name)> performers)
    {
        var root = TryParse(json);
        if (root is null)
        {
            return new Conversion(json ?? string.Empty, [], [], []);
        }

        var dropped = new List<string>();
        var collapses = new List<CaseCollapse>();
        var discarded = new List<DiscardedDestination>();

        var tagLookup = BuildLookup(tags);
        var performerLookup = BuildLookup(performers);

        ConvertNameList(root, LegacyExcludeTags, ExcludeTagIds, tagLookup, dropped, collapses);
        ConvertGroup(root, TagsGroup, tagLookup, dropped, collapses);
        ConvertGroup(root, PerformersGroup, performerLookup, dropped, collapses);
        ConvertDestinationKeys(root, tagLookup, dropped, collapses, discarded);

        return new Conversion(root.ToJsonString(), dropped, collapses, discarded);
    }

    /// <summary><c>Rule</c> names the field and its key or index, for the log.</summary>
    public sealed record RewrittenDestination(string Rule, string From, string ToRoot, string ToTemplate);

    /// <summary>A rule removed because its stored root lies under no Cove library path.</summary>
    public sealed record DroppedDestination(string Rule, string Stored);

    /// <remarks>
    /// <c>Deferred</c> means there was work but no library paths to do it against, so the caller must not
    /// stamp. <c>RemovedEmptyRoutes</c> counts stored empty values that once meant "no route". Removing them
    /// changes no routing, but the blob still has to be written back.
    /// </remarks>
    public sealed record DestinationConversion(
        string Json,
        IReadOnlyList<RewrittenDestination> Rewritten,
        IReadOnlyList<DroppedDestination> Dropped,
        bool Deferred,
        int RemovedEmptyRoutes = 0)
    {
        public bool Changed => Rewritten.Count > 0 || Dropped.Count > 0 || RemovedEmptyRoutes > 0;
    }

    /// <summary>Whether a destination is still stored as a bare path.</summary>
    public static bool HasLegacyDestinations(string? json)
    {
        var root = TryParse(json);
        return root is not null && CollectDestinationSites(root).Count > 0;
    }

    /// <summary>Rewrites every destination stored as an absolute path into a library path plus a template.</summary>
    /// <remarks>
    /// Files stay where they are. A rule used to put an item at its root with the global folder template
    /// under it, so <c>I:/Downloads/P/videos</c> under library path <c>I:/Downloads/P</c> with template
    /// <c>$studio</c> becomes root <c>I:/Downloads/P</c> and template <c>videos/$studio</c>. A stored path
    /// under no library path is dropped, because any root chosen for it would move files. No root is written
    /// for the global template: an empty <see cref="RenamerOptions.FolderRoot"/> already means the file's
    /// own library path, which is where that template was always rendered. Run after <see cref="Convert"/>.
    /// </remarks>
    public static DestinationConversion ConvertDestinationsToRoots(
        string json, IReadOnlyList<string> libraryRoots)
    {
        var root = TryParse(json);
        if (root is null)
        {
            return new DestinationConversion(json, [], [], Deferred: false);
        }

        string folderTemplate = StringOf(Property(root, FolderTemplate)) ?? string.Empty;
        var sites = CollectDestinationSites(root);
        if (sites.Count == 0)
        {
            return new DestinationConversion(json, [], [], Deferred: false);
        }

        // An empty list looks the same as Cove not having supplied its library paths yet.
        if (libraryRoots.Count == 0)
        {
            return new DestinationConversion(json, [], [], Deferred: true);
        }

        var rewritten = new List<RewrittenDestination>();
        var dropped = new List<DroppedDestination>();
        int removedEmptyRoutes = 0;

        foreach (var site in sites)
        {
            string stored = site.Stored;

            if (stored.Length == 0)
            {
                if (site.EmptyIsNoRoute)
                {
                    site.Drop();
                    removedEmptyRoutes++;
                    continue;
                }

                // An empty root meant the file's own place, which an empty library path still means.
                site.Write(string.Empty, folderTemplate);
                rewritten.Add(new RewrittenDestination(site.Rule, stored, string.Empty, folderTemplate));
                continue;
            }

            string? containing = PathConfinement.ContainingRoot(stored, libraryRoots);
            if (containing is null)
            {
                site.Drop();
                dropped.Add(new DroppedDestination(site.Rule, stored));
                continue;
            }

            string remainder = NormalizeSlash(stored).TrimEnd('/')[containing.Length..].Trim('/');
            string template = JoinPath(remainder, folderTemplate);
            site.Write(containing, template);
            rewritten.Add(new RewrittenDestination(site.Rule, stored, containing, template));
        }

        return new DestinationConversion(
            root.ToJsonString(), rewritten, dropped, Deferred: false, removedEmptyRoutes);
    }

    // EmptyIsNoRoute marks the one field where a stored empty value meant "no route". It has to be removed:
    // a bare string does not bind to Destination, and converting it would make it a route.
    private sealed record DestinationSite(
        string Rule,
        string Stored,
        Action<string, string> Write,
        Action Drop,
        bool EmptyIsNoRoute = false);

    private static List<DestinationSite> CollectDestinationSites(JsonObject root)
    {
        var sites = new List<DestinationSite>();
        AddMapSites(root, sites);
        AddPathRuleSites(root, sites);
        AddUnorganizedSite(root, sites);
        return sites;
    }

    private static void AddMapSites(JsonObject root, List<DestinationSite> sites)
    {
        foreach (string mapName in new[] { StudioDestinations, TagDestinations })
        {
            if (Property(root, mapName) is not JsonObject map)
            {
                continue;
            }

            foreach (string key in map.Select(entry => entry.Key).ToList())
            {
                if (StringOf(map[key]) is not { } stored)
                {
                    continue;
                }

                string mapKey = key;
                sites.Add(new DestinationSite(
                    $"{mapName}[{mapKey}]",
                    stored,
                    (r, t) => map[mapKey] = Pair(r, t),
                    () => map.Remove(mapKey)));
            }
        }
    }

    private static void AddPathRuleSites(JsonObject root, List<DestinationSite> sites)
    {
        if (Property(root, PathDestinations) is not JsonArray rules)
        {
            return;
        }

        // In reverse, so removing an element does not shift an index that a later Drop captured.
        for (int i = rules.Count - 1; i >= 0; i--)
        {
            if (rules[i] is not JsonObject rule
                || PropertyName(rule, PathRuleDest) is not { } member
                || StringOf(rule[member]) is not { } stored)
            {
                continue;
            }

            int index = i;
            sites.Add(new DestinationSite(
                $"{PathDestinations}[{index}]",
                stored,
                (r, t) => rule[member] = Pair(r, t),
                () => rules.RemoveAt(index)));
        }
    }

    private static void AddUnorganizedSite(JsonObject root, List<DestinationSite> sites)
    {
        if (PropertyName(root, UnorganizedDestination) is { } unorganizedKey
            && StringOf(root[unorganizedKey]) is { } unorganized)
        {
            sites.Add(new DestinationSite(
                UnorganizedDestination,
                unorganized,
                (r, t) => root[unorganizedKey] = Pair(r, t),
                () => root.Remove(unorganizedKey),
                EmptyIsNoRoute: true));
        }
    }

    private static JsonObject Pair(string root, string template) => new()
    {
        ["Root"] = JsonValue.Create(root),
        ["Template"] = JsonValue.Create(template),
    };

    private static string? StringOf(JsonNode? node)
        => node?.GetValueKind() == JsonValueKind.String ? node.GetValue<string>() : null;

    private static void ConvertGroup(
        JsonObject root,
        string group,
        Dictionary<string, (int Id, IReadOnlyList<int> AlsoMatched)> lookup,
        List<string> dropped,
        List<CaseCollapse> collapses)
    {
        if (Property(root, group) is not JsonObject node)
        {
            return;
        }

        ConvertNameList(node, LegacyWhitelist, WhitelistIds, lookup, dropped, collapses);
        ConvertNameList(node, LegacyBlacklist, BlacklistIds, lookup, dropped, collapses);
    }

    // The old key is removed so that the blob never holds one rule in two spellings.
    private static void ConvertNameList(
        JsonObject owner,
        string from,
        string to,
        Dictionary<string, (int Id, IReadOnlyList<int> AlsoMatched)> lookup,
        List<string> dropped,
        List<CaseCollapse> collapses)
    {
        if (PropertyName(owner, from) is not { } storedKey || owner[storedKey] is not JsonArray names)
        {
            return;
        }

        var ids = new JsonArray();
        var seen = new HashSet<int>();
        foreach (var name in StringsOf(names))
        {
            if (!lookup.TryGetValue(name, out var hit))
            {
                dropped.Add(name);
                continue;
            }

            RecordCollapse(collapses, name, hit);
            if (seen.Add(hit.Id))
            {
                ids.Add(hit.Id);
            }
        }

        owner.Remove(storedKey);
        owner[to] = ids;
    }

    // In stored order, because the resolver took the first matching rule: when two names resolve to one id,
    // the destination that applied before is the one that survives.
    private static void ConvertDestinationKeys(
        JsonObject root,
        Dictionary<string, (int Id, IReadOnlyList<int> AlsoMatched)> lookup,
        List<string> dropped,
        List<CaseCollapse> collapses,
        List<DiscardedDestination> discarded)
    {
        if (PropertyName(root, TagDestinations) is not { } storedKey
            || root[storedKey] is not JsonObject map)
        {
            return;
        }

        var converted = new JsonObject();
        var claimedBy = new Dictionary<int, string>();

        foreach (var entry in map.ToList())
        {
            // An id here comes from a hand edit or an interrupted conversion. Looked up as a name it would
            // match nothing and a live rule would be dropped.
            if (IsId(entry.Key, out int existing))
            {
                Claim(existing, entry.Key);
                continue;
            }

            if (!lookup.TryGetValue(entry.Key, out var hit))
            {
                dropped.Add(entry.Key);
                continue;
            }

            RecordCollapse(collapses, entry.Key, hit);
            Claim(hit.Id, entry.Key);

            void Claim(int id, string key)
            {
                if (claimedBy.TryGetValue(id, out var winner))
                {
                    discarded.Add(new DiscardedDestination(key, id, winner));
                    return;
                }

                claimedBy[id] = key;
                converted[id.ToString(CultureInfo.InvariantCulture)] =
                    map[key]?.DeepClone();
            }
        }

        root.Remove(storedKey);
        root[TagDestinations] = converted;
    }

    private static void RecordCollapse(
        List<CaseCollapse> collapses,
        string name,
        (int Id, IReadOnlyList<int> AlsoMatched) hit)
    {
        if (hit.AlsoMatched.Count > 0)
        {
            collapses.Add(new CaseCollapse(name, hit.Id, hit.AlsoMatched));
        }
    }

    // The lowest id wins, because rows arrive in no defined order and the choice must not vary by install.
    private static Dictionary<string, (int Id, IReadOnlyList<int> AlsoMatched)> BuildLookup(
        IReadOnlyList<(int Id, string Name)> rows)
    {
        var lookup = new Dictionary<string, (int, IReadOnlyList<int>)>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
        {
            var ids = group.Select(r => r.Id).OrderBy(id => id).ToList();
            lookup[group.Key] = (ids[0], ids.Skip(1).ToList());
        }

        return lookup;
    }

    private static bool IsId(string key) => IsId(key, out _);

    private static bool IsId(string key, out int id)
        => int.TryParse(key, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out id);

    private static JsonObject? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The blob's own spelling of the property, matched without case because RenamerOptions.JsonOptions
    // binds that way. An exact match would leave such a blob unconverted and still stamp it as done.
    private static string? PropertyName(JsonObject? owner, string name)
    {
        if (owner is null)
        {
            return null;
        }

        foreach (var entry in owner)
        {
            if (string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Key;
            }
        }

        return null;
    }

    private static JsonNode? Property(JsonObject? owner, string name)
        => PropertyName(owner, name) is { } key ? owner![key] : null;

    private static JsonObject? Group(JsonObject? root, string name) => Property(root, name) as JsonObject;

    private static IEnumerable<string> NamesIn(JsonObject? owner, string key)
        => Property(owner, key) is JsonArray array ? StringsOf(array) : [];

    private static IEnumerable<string> KeysIn(JsonObject? owner, string key)
        => Property(owner, key) is JsonObject map ? map.Select(e => e.Key) : [];

    private static IEnumerable<string> StringsOf(JsonArray array)
    {
        foreach (var item in array)
        {
            if (item?.GetValueKind() == JsonValueKind.String)
            {
                string value = item.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    yield return value;
                }
            }
        }
    }

    private static void Collect(List<string> into, IEnumerable<string> names) => into.AddRange(names);

    private static IReadOnlyList<string> Distinct(List<string> names)
        => [.. names.Distinct(StringComparer.OrdinalIgnoreCase)];
}
