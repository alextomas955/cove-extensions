using System.Text.RegularExpressions;

using Microsoft.Extensions.Logging;
using Renamer.Options;

namespace Renamer.Planner;

// The per-batch routing lookups, built once per batch so the DestinationResolver never re-parses per
// entity. The studio, tag and exclude sets key on stable ids, never on names. The exact path maps use
// DestinationResolver.SourcePathComparer over NormalizeSourcePath keys. Every regex is parsed at build
// time with a match timeout that bounds a catastrophic-backtracking pattern, so an invalid pattern never
// reaches the resolver. A null or empty exclude member means none is configured.
//
// A studio exclude matches the entity's own StudioId or any of its ParentStudios ancestor ids.
public sealed record RouteLookups(
    IReadOnlyDictionary<int, Destination> StudioIdToDest,
    IReadOnlyDictionary<int, Destination> TagIdToDest,
    IReadOnlyDictionary<string, Destination> PathExactToDest,
    IReadOnlyList<(Regex Pattern, Destination Dest)> PathRegexRules,
    IReadOnlySet<int>? ExcludeTagIds = null,
    IReadOnlySet<int>? ExcludeStudioIds = null,
    IReadOnlySet<string>? ExcludePathsExact = null,
    IReadOnlyList<Regex>? ExcludePathRegex = null)
{
    private static readonly TimeSpan RegexMatchTimeout = TimeSpan.FromMilliseconds(100);

    // A pattern that fails to parse is skipped and logged, and does not fail the batch.
    public static RouteLookups From(RenamerOptions o, ILogger log)
    {
        var (exact, regexRules) = Split(o.PathDestinations.Select(r => (r.Pattern, r.IsRegex, r.Dest)), log);
        var (excludeExact, excludeRegex) = Split(o.ExcludePaths.Select(r => (r.Pattern, r.IsRegex, true)), log);

        return new RouteLookups(
            o.StudioDestinations,
            o.TagDestinations,
            exact,
            regexRules,
            new HashSet<int>(o.ExcludeTagIds),
            new HashSet<int>(o.ExcludeStudioIds),
            excludeExact.Keys.ToHashSet(DestinationResolver.SourcePathComparer),
            [.. excludeRegex.Select(r => r.Pattern)]);
    }

    // The first exact rule for a path wins, preserving user order.
    private static (Dictionary<string, T> Exact, List<(Regex Pattern, T Value)> Regexes) Split<T>(
        IEnumerable<(string Pattern, bool IsRegex, T Value)> rules, ILogger log)
    {
        var exact = new Dictionary<string, T>(DestinationResolver.SourcePathComparer);
        var regexes = new List<(Regex, T)>();
        foreach (var (pattern, isRegex, value) in rules)
        {
            if (!isRegex)
            {
                exact.TryAdd(DestinationResolver.NormalizeSourcePath(pattern), value);
                continue;
            }

            try
            {
                regexes.Add((new Regex(pattern, RegexOptions.None, RegexMatchTimeout), value));
            }
            catch (ArgumentException ex)
            {
                RouteLookupsLog.InvalidRouteRegex(log, pattern, ex.Message);
            }
        }

        return (exact, regexes);
    }
}

// Apart from the record, because the generator declares its methods in classes only.
internal static partial class RouteLookupsLog
{
    [LoggerMessage(
        EventId = 1030, Level = LogLevel.Warning,
        Message = "[Renamer] routing: skipped invalid source-path regex '{Pattern}': {Reason}")]
    public static partial void InvalidRouteRegex(ILogger logger, string pattern, string reason);
}
