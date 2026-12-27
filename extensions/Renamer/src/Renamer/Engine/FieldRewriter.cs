using Renamer.Options;

namespace Renamer.Engine;

public static class FieldRewriter
{
    public static string RewriteScalar(string tokenName, string value, RenamerOptions o)
    {
        foreach (var rule in o.FieldReplacers)
        {
            if (rule.Find.Length == 0)
            {
                continue;
            }

            if (string.Equals(rule.TargetToken, tokenName, StringComparison.OrdinalIgnoreCase))
            {
                value = value.Replace(rule.Find, rule.Replace, StringComparison.Ordinal);
            }
        }

        if (o.SqueezeStudioNames
            && string.Equals(tokenName, Tokens.Studio, StringComparison.OrdinalIgnoreCase))
        {
            value = value.Replace(" ", string.Empty);
        }

        if (o.StripLeadingArticles
            && string.Equals(tokenName, Tokens.Title, StringComparison.OrdinalIgnoreCase))
        {
            value = StripLeadingArticle(value, o.Articles);
        }

        return value;
    }

    // Whole words only: "Eve" is dropped from "Eve Goes Home" but kept for "Evelyn Goes Home".
    public static IReadOnlyList<string> DropPerformersInTitle(
        IReadOnlyList<string> performers, string resolvedTitle, RenamerOptions o)
    {
        if (!o.PreventTitlePerformer)
        {
            return performers;
        }

        return performers.Where(p => !NameIsWholeWordInTitle(p, resolvedTitle)).ToList();
    }

    public static IReadOnlyList<RenamerPerformer> DropPerformersInTitle(
        IReadOnlyList<RenamerPerformer> performers, string resolvedTitle, RenamerOptions o)
    {
        if (!o.PreventTitlePerformer)
        {
            return performers;
        }

        return performers.Where(p => !NameIsWholeWordInTitle(p.Name, resolvedTitle)).ToList();
    }

    // Written out, so that a name is never compiled as a regex.
    private static bool NameIsWholeWordInTitle(string name, string title)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return false;
        }

        int from = 0;
        while (from <= title.Length - trimmed.Length)
        {
            int idx = title.IndexOf(trimmed, from, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return false;
            }

            bool leftOk = idx == 0 || !char.IsLetterOrDigit(title[idx - 1]);
            int end = idx + trimmed.Length;
            bool rightOk = end == title.Length || !char.IsLetterOrDigit(title[end]);
            if (leftOk && rightOk)
            {
                return true;
            }

            from = idx + 1;
        }

        return false;
    }

    // "Foo/Foo/Bar" becomes "Foo/Bar", and "Foo/Bar/Foo" stays.
    public static List<string> CollapseConsecutive(IEnumerable<string> segments, RenamerOptions o)
    {
        if (!o.PreventConsecutiveSegments)
        {
            return segments.ToList();
        }

        var result = new List<string>();
        foreach (var seg in segments)
        {
            if (result.Count == 0
                || !string.Equals(result[^1], seg, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(seg);
            }
        }

        return result;
    }

    // The first article that matches is removed, and only before a space, so "Theatre" stays.
    private static string StripLeadingArticle(string value, List<string> articles)
    {
        foreach (var article in articles)
        {
            if (article.Length == 0)
            {
                continue;
            }

            if (value.Length > article.Length
                && value.AsSpan(0, article.Length).Equals(article, StringComparison.OrdinalIgnoreCase)
                && char.IsWhiteSpace(value[article.Length]))
            {
                return value[article.Length..].TrimStart();
            }
        }

        return value;
    }
}
