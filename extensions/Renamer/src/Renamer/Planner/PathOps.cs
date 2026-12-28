using System.Globalization;

namespace Renamer.Planner;

// The one rule for whether two paths name the same file. The planner and the executor both use it, and a
// second copy could make them disagree about a file.
internal static class PathOps
{
    internal static string NormalizeSlash(string p) => p.Replace('\\', '/');

    internal static string ToNative(string p) => p.Replace('/', Path.DirectorySeparatorChar);

    // Empty when the path has no folder.
    internal static string DirOf(string fullPath)
    {
        string p = NormalizeSlash(fullPath);
        int slash = p.LastIndexOf('/');
        return slash >= 0 ? p[..slash] : "";
    }

    // The whole value when it has no separator.
    internal static string BasenameOf(string fullPath)
    {
        string p = NormalizeSlash(fullPath);
        int slash = p.LastIndexOf('/');
        return slash >= 0 ? p[(slash + 1)..] : p;
    }

    // The dot stays on the extension. A dotfile is all name.
    internal static (string filename, string ext) SplitBasename(string basename)
    {
        int dot = basename.LastIndexOf('.');
        return dot > 0 ? (basename[..dot], basename[dot..]) : (basename, "");
    }

    // Only the last extension goes: "video.en.vtt" gives "video.en".
    internal static string StemOf(string basename)
    {
        int dot = basename.LastIndexOf('.');
        return dot > 0 ? basename[..dot] : basename;
    }

    internal static string JoinPath(string a, string b)
    {
        string left = NormalizeSlash(a);
        string right = NormalizeSlash(b);

        if (string.IsNullOrEmpty(left))
        {
            return right;
        }

        if (string.IsNullOrEmpty(right))
        {
            return left;
        }

        return left.TrimEnd('/') + "/" + right.TrimStart('/');
    }

    // "name", " ({n})" and ".mkv" give "name (1).mkv".
    internal static string ApplySuffix(string filename, string ext, string suffixFormat, int counter)
        => filename
            + suffixFormat.Replace("{n}", counter.ToString(CultureInfo.InvariantCulture))
            + ext;

    // Ignores case where the platform's file systems usually do. There a rename that changes only case finds
    // its target taken by the file itself, and an exact compare would add a needless number.
    //
    // The platform is a guess about the volume. On a case-sensitive macOS volume this matches too much, and on
    // a Windows share mounted under Linux too little, which adds the needless number. No file is overwritten
    // either way.
    internal static bool PathsEqual(string? a, string b) =>
        PathComparer.Equals(NormalizeSlash(a ?? ""), NormalizeSlash(b));

    // Only for paths already in forward-slash form.
    internal static StringComparer PathComparer =>
        PathsIgnoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // The same rule for a place that cannot take a comparer, such as a database query.
    internal static bool PathsIgnoreCase => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    // A cross-volume copy is written under this marker and random hex characters, then renamed.
    internal const string InFlightMarker = ".rnm";

    internal const int InFlightRandomChars = 8;

    internal static readonly int InFlightSuffixLength = InFlightMarker.Length + InFlightRandomChars;
}
