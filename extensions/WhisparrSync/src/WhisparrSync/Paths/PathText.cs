namespace WhisparrSync.Paths;

/// <summary>
/// The rules for a path as text, for Whisparr's paths and Cove's alike. Performs no I/O and never
/// asks which platform this process runs on.
/// </summary>
internal static class PathText
{
    internal const string Separator = "/";

    /// <summary><see cref="TailBelow"/> answers null for the root itself.</summary>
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

    /// <summary>
    /// Whether both name one place on the system that spelled them. A path that begins with one separator
    /// is of a system where another case is another folder. Two separators name a Windows share.
    /// </summary>
    internal static bool IsSame(string? path, string? other)
    {
        if (path is null || other is null)
        {
            return false;
        }

        var normalized = Normalize(path);
        return string.Equals(
            normalized,
            Normalize(other),
            normalized.StartsWith('/') && !normalized.StartsWith("//", StringComparison.Ordinal)
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase);
    }

    // Roots nest, so the deepest one answers. Two roots can differ only in case, and then the one
    // spelled as the path is answers.
    internal static string? MostSpecificRoot(string path, IReadOnlyList<string> roots)
        => roots
            .Where(root => IsAtOrBelow(path, root))
            .OrderByDescending(root => Normalize(root).Length)
            .ThenByDescending(root => PrefixOf(path).StartsWith(PrefixOf(root), StringComparison.Ordinal))
            .FirstOrDefault();

    /// <summary>
    /// The first folder below <paramref name="root"/> on the way to <paramref name="path"/>, or the root
    /// where the path is directly in it.
    /// </summary>
    internal static string FirstFolderBelow(string root, string path)
        => TailBelow(path, root) is { } tail && tail.IndexOf('/') is var cut and >= 0
            ? Normalize(path)[..^(tail.Length - cut)]
            : root;

    // Null when the path is not below the root. Compared without case, because both strings come
    // from one system describing its own files.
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

    // Null when the result leaves the root. Compared ordinally: the candidate is built from the
    // root, so a difference in case means a parent-directory segment moved it elsewhere.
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

    // Split by hand, because the platform's path helpers follow the machine this runs on and these
    // paths can be from another one.
    internal static string LeafOf(string path)
    {
        var normalized = Normalize(path);
        var cut = normalized.LastIndexOf('/');
        return cut < 0 ? normalized : normalized[(cut + 1)..];
    }

    /// <summary>Null where no folder is above it.</summary>
    internal static string? FolderOf(string path)
    {
        var normalized = Normalize(path);
        var cut = normalized.LastIndexOf('/');
        return cut <= 0 ? null : normalized[..cut];
    }

    internal static string Normalize(string path)
    {
        var slashed = path.Replace('\\', '/').Trim();
        return slashed.Length > 1 ? slashed.TrimEnd('/') : slashed;
    }

    /// <summary>
    /// Trailing separators of either kind are dropped, except in a root that is nothing else. Case
    /// is kept, because two casings can be two roots.
    /// </summary>
    internal static string NormaliseRoot(string? root)
    {
        if (string.IsNullOrEmpty(root))
        {
            return "";
        }

        var trimmed = root.TrimEnd('/', '\\');
        return trimmed.Length == 0 ? root[..1] : trimmed;
    }

    // The trailing separator keeps out a sibling whose name begins with the root's own name.
    internal static string PrefixOf(string root) => Normalize(root).TrimEnd('/') + "/";

    // Not the platform's resolver, which anchors a path to this process's drive and working
    // directory. A parent segment with nothing left to remove is dropped, so the containment check
    // that follows sees a path shorter than its root. Two leading slashes name a Windows network
    // share. With one, Windows reads the server's name as a folder on the current drive.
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
