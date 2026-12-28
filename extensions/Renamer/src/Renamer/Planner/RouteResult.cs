using Renamer.Options;

namespace Renamer.Planner;

// In the order the resolver tries them, except the last two.
public enum RouteCategory
{
    Excluded,

    Unorganized,

    Tag,

    Studio,

    SourcePath,

    // A source-path regex, for routing or for an exclude, passed its match timeout.
    RuleTimedOut,

    Unmatched,
}

// MatchedRule is a short label for the preview and the log. Destination is null for Unmatched, which takes
// the default, and for Excluded and RuleTimedOut, which are never rendered.
public sealed record RouteResult(RouteCategory Category, string MatchedRule, Destination? Destination);
