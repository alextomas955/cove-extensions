using System.Text.RegularExpressions;

using Renamer.Options;

namespace Renamer.Planner;

// The order of the categories in Resolve is a contract with the user: excludes, unorganized, tag, studio
// and its parents, source path. Within a category the user's first matching rule wins.
public static class DestinationResolver
{
    // Two spellings are one folder exactly when PathOps says they are one file.
    public static StringComparer SourcePathComparer => PathOps.PathComparer;

    public static string NormalizeSourcePath(string path) => path.TrimEnd('/');

    public static RouteResult Resolve(RenamerEntity e, RenamerOptions o, RouteLookups lk)
    {
        if (ResolveExclusion(e, lk) is { } excluded)
        {
            return excluded;
        }

        if (!e.Organized && o.UnorganizedDestination is { } unorganized)
        {
            return new RouteResult(RouteCategory.Unorganized, "Unorganized", unorganized);
        }

        return RouteByTag(e, lk)
            ?? RouteByStudio(e, lk)
            ?? RouteBySourcePath(e, lk)
            ?? new RouteResult(RouteCategory.Unmatched, "Default", null);
    }

    private static RouteResult? RouteByTag(RenamerEntity e, RouteLookups lk)
    {
        foreach (var (tagId, tagName) in e.TagRefs)
        {
            if (lk.TagIdToDest.TryGetValue(tagId, out var tagDest))
            {
                return new RouteResult(RouteCategory.Tag, $"Tag:{tagName}", tagDest);
            }
        }

        return null;
    }

    private static RouteResult? RouteByStudio(RenamerEntity e, RouteLookups lk)
    {
        if (e.StudioId is int direct && lk.StudioIdToDest.TryGetValue(direct, out var directDest))
        {
            return new RouteResult(RouteCategory.Studio, $"Studio:{direct}(direct)", directDest);
        }

        if (e.ParentStudios is { } ancestors)
        {
            // Nearest parent first.
            foreach (var (ancestorId, _) in ancestors)
            {
                if (lk.StudioIdToDest.TryGetValue(ancestorId, out var ancestorDest))
                {
                    return new RouteResult(RouteCategory.Studio, $"Studio:{ancestorId}(ancestor)", ancestorDest);
                }
            }
        }

        return null;
    }

    // An item with several files routes by the folder of the first one.
    private static RouteResult? RouteBySourcePath(RenamerEntity e, RouteLookups lk)
    {
        if (e.Files.Count == 0)
        {
            return null;
        }

        var sourcePath = e.Files[0].ParentFolderPath;

        if (lk.PathExactToDest.TryGetValue(NormalizeSourcePath(sourcePath), out var exactDest))
        {
            return new RouteResult(RouteCategory.SourcePath, "SourcePath:exact", exactDest);
        }

        foreach (var (pattern, regexDest) in lk.PathRegexRules)
        {
            if (TryMatch(pattern, sourcePath) is not { } matched)
            {
                return TimedOut("SourcePath:regex", pattern);
            }

            if (matched)
            {
                return new RouteResult(RouteCategory.SourcePath, "SourcePath:regex", regexDest);
            }
        }

        return null;
    }

    private static RouteResult? ResolveExclusion(RenamerEntity e, RouteLookups lk)
        => ExcludeByTag(e, lk) ?? ExcludeByStudio(e, lk) ?? ExcludeBySourcePath(e, lk);

    private static RouteResult? ExcludeByTag(RenamerEntity e, RouteLookups lk)
    {
        if (lk.ExcludeTagIds is not { Count: > 0 } excludeTags)
        {
            return null;
        }

        foreach (var (tagId, tagName) in e.TagRefs)
        {
            if (excludeTags.Contains(tagId))
            {
                return new RouteResult(RouteCategory.Excluded, $"Exclude:Tag:{tagName}", null);
            }
        }

        return null;
    }

    private static RouteResult? ExcludeByStudio(RenamerEntity e, RouteLookups lk)
    {
        if (lk.ExcludeStudioIds is not { Count: > 0 } excludeStudios)
        {
            return null;
        }

        if (e.StudioId is int directStudio && excludeStudios.Contains(directStudio))
        {
            return new RouteResult(RouteCategory.Excluded, $"Exclude:Studio:{directStudio}(direct)", null);
        }

        if (e.ParentStudios is { } excludeAncestors)
        {
            foreach (var (ancestorId, _) in excludeAncestors)
            {
                if (excludeStudios.Contains(ancestorId))
                {
                    return new RouteResult(RouteCategory.Excluded, $"Exclude:Studio:{ancestorId}(ancestor)", null);
                }
            }
        }

        return null;
    }

    private static RouteResult? ExcludeBySourcePath(RenamerEntity e, RouteLookups lk)
    {
        if (e.Files.Count == 0
            || (lk.ExcludePathsExact is not { Count: > 0 } && lk.ExcludePathRegex is not { Count: > 0 }))
        {
            return null;
        }

        var excludeSrc = e.Files[0].ParentFolderPath;

        if (lk.ExcludePathsExact is { Count: > 0 } excludeExact
            && excludeExact.Contains(NormalizeSourcePath(excludeSrc)))
        {
            return new RouteResult(RouteCategory.Excluded, "Exclude:Path:exact", null);
        }

        if (lk.ExcludePathRegex is not { Count: > 0 } excludeRegex)
        {
            return null;
        }

        foreach (var pattern in excludeRegex)
        {
            if (TryMatch(pattern, excludeSrc) is not { } matched)
            {
                return TimedOut("Exclude:Path:regex", pattern);
            }

            if (matched)
            {
                return new RouteResult(RouteCategory.Excluded, "Exclude:Path:regex", null);
            }
        }

        return null;
    }

    // Null when the match timed out. Whether the rule applies is then unknown, and either guess could move a
    // file the user meant to keep, so the item is skipped.
    private static bool? TryMatch(Regex pattern, string input)
    {
        try
        {
            return pattern.IsMatch(input);
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private static RouteResult TimedOut(string rule, Regex pattern)
        => new(RouteCategory.RuleTimedOut, $"{rule}:{pattern}", null);
}
