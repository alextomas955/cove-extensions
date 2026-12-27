namespace WhisparrSync.Paths;

/// <summary>The rules for a path as text: how it is spelled, and which folder holds it.</summary>
/// <remarks>
/// Pure, and performs no I/O. Whisparr's paths and Cove's go through the same rules, so nothing here
/// asks the platform this process runs on.
/// </remarks>
internal static class PathText
{
    // Not the platform's separator. These paths are a Linux container's whichever machine this code
    // runs on, so taking it from the running process would answer differently in a test.
    internal const string Separator = "/";

    /// <summary>Whether <paramref name="path"/> is the root itself or sits under it.</summary>
    /// <remarks>
    /// A library keeps files directly in a root as readily as in folders under it, and such a folder
    /// has to resolve to that root. <see cref="TailBelow"/> answers null for it, because the tail
    /// below a root the path equals is empty rather than absent, and every caller of that method
    /// wants a tail to rebuild a path from.
    /// </remarks>
    internal static bool IsAtOrBelow(string path, string root)
    {
        var normalizedRoot = Normalize(root).TrimEnd('/');
        if (normalizedRoot.Length == 0)
        {
            return false;
        }

        var normalizedPath = Normalize(path).TrimEnd('/');
        return string.Equals(normalizedPath, normalizedRoot, StringComparison.OrdinalIgnoreCase)
            || TailBelow(path, root) is not null;
    }

    // The root that is or holds the path, or null. Roots nest, so the deepest one answers: a
    // shallower one would answer for a path its own child root holds. Two roots can differ only in case
    // where file names do not ignore it, and then the one spelled as the path is answers.
    internal static string? MostSpecificRoot(string path, IReadOnlyList<string> roots)
        => roots
            .Where(root => IsAtOrBelow(path, root))
            .OrderByDescending(root => Normalize(root).Length)
            .ThenByDescending(root => PrefixOf(path).StartsWith(PrefixOf(root), StringComparison.Ordinal))
            .FirstOrDefault();

    // The part of the path below the root, or null when it is not under it.
    // Compared case-insensitively: both strings come from the same instance describing its own
    // filesystem, so a difference of case is a difference of spelling and not of folder.
    internal static string? TailBelow(string path, string root)
    {
        if (Normalize(root).Length == 0)
        {
            return null;
        }

        var prefix = PrefixOf(root);
        var normalizedPath = Normalize(path);
        return normalizedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? normalizedPath[prefix.Length..]
            : null;
    }

    // The tail placed under the root, or null when the result leaves that root. Containment is
    // checked against the root plus a separator, ordinally: the candidate is built from the root,
    // so a difference of case means a parent-directory segment moved the result elsewhere.
    internal static string? CandidateUnder(string root, string tail)
    {
        var normalizedRoot = Canonicalize(Normalize(root)).TrimEnd('/');
        if (normalizedRoot.Length == 0)
        {
            return null;
        }

        var candidate = Canonicalize(normalizedRoot + Separator + Normalize(tail).TrimStart('/'));
        return candidate.StartsWith(normalizedRoot + Separator, StringComparison.Ordinal)
            ? candidate
            : null;
    }

    // The last segment of a path, which is the whole of it where there is no folder above. Split
    // over the string rather than through the platform's path helpers: these paths are a Linux
    // container's whichever machine this code runs on.
    internal static string LeafOf(string path)
    {
        var normalized = Normalize(path);
        var cut = normalized.LastIndexOf('/');
        return cut < 0 ? normalized : normalized[(cut + 1)..];
    }

    /// <summary>The folder <paramref name="path"/> is in, or null where no folder is above it.</summary>
    internal static string? FolderOf(string path)
    {
        var normalized = Normalize(path);
        var cut = normalized.LastIndexOf('/');
        return cut <= 0 ? null : normalized[..cut];
    }

    // One spelling of a path: forward slashes, no trailing separator beyond a bare root.
    internal static string Normalize(string path)
    {
        var slashed = path.Replace('\\', '/').Trim();
        return slashed.Length > 1 ? slashed.TrimEnd('/') : slashed;
    }

    /// <summary>The one spelling that a library root or a root folder is stored and compared under.</summary>
    /// <remarks>
    /// Trailing separators are dropped, in both spellings, so a reporter that appends one and a
    /// reporter that does not name the same root. A root that is nothing but separators keeps one, so
    /// the root of a filesystem stays addressable. Case is left alone: on the platforms these paths
    /// come from, two casings are two different roots.
    /// </remarks>
    internal static string NormaliseRoot(string? root)
    {
        if (string.IsNullOrEmpty(root))
        {
            return "";
        }

        var trimmed = root.TrimEnd('/', '\\');
        return trimmed.Length == 0 ? root[..1] : trimmed;
    }

    // What every path under the root starts with. The trailing separator keeps a sibling whose name
    // begins with the root's own name out of the match.
    internal static string PrefixOf(string root) => Normalize(root).TrimEnd('/') + "/";

    // Collapses current- and parent-directory segments over the string, not through the platform's
    // resolver, which anchors a path to the running process's drive and working directory.
    // A parent segment with nothing left to remove is dropped, so the result stays absolute and the
    // containment check that follows sees a path shorter than its root.
    // Two leading slashes name a Windows network share. With one, Windows reads the server's name as
    // a folder on the current drive.
    internal static string Canonicalize(string path)
    {
        var rooted = path.StartsWith('/');
        var onAShare = path.StartsWith("//", StringComparison.Ordinal);
        var segments = new List<string>();
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }

                continue;
            }

            segments.Add(segment);
        }

        var joined = string.Join('/', segments);
        var absolute = rooted ? "/" + joined : joined;
        return onAShare ? "/" + absolute : absolute;
    }
}
