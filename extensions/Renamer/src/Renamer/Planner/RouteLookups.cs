using System.Text.RegularExpressions;

using Microsoft.Extensions.Logging;
using Renamer.Options;

namespace Renamer.Planner;

// Built once per batch, so that no regex is parsed per item. The match timeout stops a user's pattern from
// backtracking without end.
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

    // A pattern that does not parse is skipped with a log line.
    public static RouteLookups From(RenamerOptions o, ILogger log)
    {
        List<PathDestinationRule> pathRules = o.RouteByPath == false ? [] : o.PathDestinations;
        var (exact, regexRules) = Split(pathRules.Select(r => (r.Pattern, r.IsRegex, r.Dest)), log);
        var (excludeExact, excludeRegex) = Split(o.ExcludePaths.Select(r => (r.Pattern, r.IsRegex, true)), log);

        return new RouteLookups(
            o.RouteByStudio == false ? [] : o.StudioDestinations,
            o.RouteByTag == false ? [] : o.TagDestinations,
            exact,
            regexRules,
            new HashSet<int>(o.ExcludeTagIds),
            new HashSet<int>(o.ExcludeStudioIds),
            excludeExact.Keys.ToHashSet(DestinationResolver.SourcePathComparer),
            [.. excludeRegex.Select(r => r.Pattern)]);
    }

    // The first exact rule for a path wins. A rule with no pattern is skipped, because an empty regex
    // matches every folder.
    private static (Dictionary<string, T> Exact, List<(Regex Pattern, T Value)> Regexes) Split<T>(
        IEnumerable<(string Pattern, bool IsRegex, T Value)> rules, ILogger log)
    {
        var exact = new Dictionary<string, T>(DestinationResolver.SourcePathComparer);
        var regexes = new List<(Regex, T)>();
        foreach (var (pattern, isRegex, value) in rules)
        {
            if (pattern.Length == 0)
            {
                continue;
            }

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

// Apart from the record, because the generator writes its methods into classes only.
internal static partial class RouteLookupsLog
{
    [LoggerMessage(
        EventId = 1030, Level = LogLevel.Warning,
        Message = "[Renamer] routing: skipped invalid source-path regex '{Pattern}': {Reason}")]
    public static partial void InvalidRouteRegex(ILogger logger, string pattern, string reason);
}
