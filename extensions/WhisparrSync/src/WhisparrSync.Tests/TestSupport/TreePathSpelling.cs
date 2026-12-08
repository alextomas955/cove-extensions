using WhisparrSync.Import;

namespace WhisparrSync.Tests.TestSupport;

// The one spelling both tree doubles key on, so neither can drift from the guard the shipped port
// normalises with.
internal static class TreePathSpelling
{
    public static string Spelled(string path) => PathCandidateGuard.Normalize(path);

    public static string PrefixOf(string folder) => Spelled(folder).TrimEnd('/') + "/";

    public static List<string> NamesIn(IEnumerable<string> paths, string folder)
    {
        var prefix = PrefixOf(folder);

        return [.. paths
            .Where(path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(path => path[prefix.Length..])
            .Where(name => !name.Contains('/', StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];
    }
}
