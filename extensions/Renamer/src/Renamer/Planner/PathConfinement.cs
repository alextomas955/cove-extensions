using Renamer.Options;

using static Renamer.Planner.PathOps;

namespace Renamer.Planner;

// Decides whether a rendered path may be written to, before anything touches the disk. String math only.
public static class PathConfinement
{
    // A fixed base for Path.GetFullPath, so a relative path resolves the same in any working directory.
    private static readonly string Anchor =
        OperatingSystem.IsWindows() ? @"C:\__renamer_root__" : "/__renamer_root__";

    public enum ConfinementRejection
    {
        None,

        NotAllowed,

        TooLong,
    }

    // TargetFolderPath is absolute with forward slashes, and is empty unless accepted.
    public readonly record struct ConfinementResult(
        ConfinementRejection Rejection, string TargetFolderPath, string? Reason)
    {
        public bool Accepted => Rejection == ConfinementRejection.None;
    }

    /// <remarks>
    /// Collapses ".." before the containment check, so a target that walks out of its root is refused. The
    /// engine never sees the root, so only this can compare the full path with
    /// <see cref="RenamerOptions.FullPathMax"/>.
    /// </remarks>
    public static ConfinementResult Resolve(
        string anchor,
        string destinationFolder,
        string newBasename,
        RenamerOptions options)
    {
        // Combine would trim the leading separator and turn an absolute template into a subfolder.
        if (Path.IsPathRooted(destinationFolder))
        {
            return new(
                ConfinementRejection.NotAllowed, string.Empty, "folder template is not relative");
        }

        string rootAbs = ToAbsolute(anchor);

        string targetAbs = string.IsNullOrEmpty(destinationFolder)
            ? rootAbs
            : ToAbsolute(Combine(rootAbs, destinationFolder));

        if (!IsUnderRoot(targetAbs, rootAbs))
        {
            return new(
                ConfinementRejection.NotAllowed, string.Empty,
                "folder template escapes its destination root");
        }

        return WithinBudget(targetAbs, newBasename, options);
    }

    // A suffix loop that lengthens the name must measure it again here, with the same folder as before.
    internal static ConfinementResult WithinBudget(
        string targetAbs, string newBasename, RenamerOptions options)
    {
        string fullAbs = Combine(targetAbs, newBasename);
        return fullAbs.Length > options.FullPathMax
            ? new(ConfinementRejection.TooLong, string.Empty,
                $"resolved absolute path length {fullAbs.Length} exceeds FullPathMax {options.FullPathMax}")
            : new(ConfinementRejection.None, NormalizeSlash(targetAbs), null);
    }

    /// <summary>The library path that holds <paramref name="path"/>, or <c>null</c>.</summary>
    /// <remarks>
    /// The longest one wins when several nest. So when a user adds a library path inside another, the items
    /// under it move on the next run.
    /// </remarks>
    public static string? ContainingRoot(string path, IReadOnlyList<string> roots)
    {
        string? best = null;
        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            // Normalized, because the options conversion stores this value as a destination's root.
            string normalized = NormalizeSlash(root).TrimEnd('/');
            if (IsUnderRoot(path, normalized) && (best is null || normalized.Length > best.Length))
            {
                best = normalized;
            }
        }

        return best;
    }

    private static string ToAbsolute(string path)
    {
        string native = path.Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFullPath(native, Anchor);
    }

    private static string Combine(string a, string b)
        => a.TrimEnd('/', '\\') + "/" + b.TrimStart('/', '\\');

    // The trailing separator keeps "/rootEvil" from counting as inside "/root".
    internal static bool IsUnderRoot(string candidate, string root)
    {
        string c = NormalizeSlash(candidate).TrimEnd('/');
        string r = NormalizeSlash(root).TrimEnd('/');

        var cmp = PathsIgnoreCase
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        return string.Equals(c, r, cmp) || c.StartsWith(r + "/", cmp);
    }
}
