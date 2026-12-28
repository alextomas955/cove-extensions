using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>Where a tree, a scene's folder inside it and one link name are. Performs no
/// I/O.</summary>
/// <remarks>
/// A link is named for the identity of its file, so a rename on either side never adds a second
/// link. <see cref="TreeLinkRemovalGuard"/> depends on it too. The link keeps the library file's
/// extension, because Cove and Whisparr both need it to see a media file.
/// </remarks>
internal static class TreePathGuard
{
    internal const string TreeFolder = ".wsync";

    // Cove's scan honours this file in any directory, for everything below it.
    internal const string IgnoreFileName = ".coveignore";

    // Long enough for the identifiers of either metadata source, and short enough to leave room
    // under a file system's path length limit.
    private const int FolderNameCap = 64;

    private const int MarkerHexLength = 8;

    private static readonly SearchValues<char> HexDigits =
        SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>Null where the composition would leave the library root.</summary>
    public static string? TreeRootUnder(string coveRoot)
        => PathText.CandidateUnder(coveRoot, TreeFolder);

    /// <summary>
    /// Two identifiers never share a folder, because the scenes would attach each other's files. A
    /// name that is not the identifier itself is therefore marked with a digest of it. Null where
    /// the composition would leave the tree.
    /// </summary>
    public static string? EntityFolderIn(string treeRoot, string remoteId)
        => PathText.CandidateUnder(treeRoot, FolderNameFor(remoteId));

    /// <summary>
    /// The identifier a scene's folder is named for, or null where the name was shortened or is not
    /// this extension's.
    /// </summary>
    /// <remarks>
    /// A short name with a digest reads as an identifier too. No scene carries that one, so what is
    /// asked about it finds nothing.
    /// </remarks>
    public static string? RemoteIdIn(string folderName)
        => string.Equals(FolderNameFor(folderName), folderName, StringComparison.Ordinal) ? folderName : null;

    /// <summary>Null where the composition would leave the folder.</summary>
    public static string? LinkPathIn(
        string entityFolder, FileIdentity identity, string libraryFilePath)
        => PathText.CandidateUnder(
            entityFolder,
            Spelled(identity) + Path.GetExtension(PathText.Normalize(libraryFilePath)));

    /// <summary>
    /// For a library name that another file already holds. The same file always gets the same name,
    /// so a second delivery finds its own file there. The original name stays in front, so this is
    /// never a composed name.
    /// </summary>
    public static string NameBesideAnother(string name, FileIdentity identity)
    {
        var extension = Path.GetExtension(name);
        return name[..^extension.Length] + " (" + Spelled(identity) + ")" + extension;
    }

    /// <summary>
    /// <paramref name="identity"/> has to be read at the name itself. A name that spells another
    /// file's identity, or none, is not this extension's and is never removed.
    /// </summary>
    /// <remarks>
    /// Only the file number is compared, because some file systems report a new volume number after
    /// a restart.
    /// </remarks>
    public static bool IsComposedName(string name, FileIdentity identity)
        => string.Equals(NumberSpelledIn(name), InHex(identity.Number), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the name can be a link's, where the identity of its file could not be read. Never enough to
    /// remove it.
    /// </summary>
    public static bool HasTheFormOfALink(string name) => NumberSpelledIn(name) is not null;

    /// <summary>
    /// Null where the path is in no tree. A tree is only at the top of a library root, so a folder
    /// merely named like one is not a tree.
    /// </summary>
    public static string? RootOfTreeHolding(string path, IReadOnlyList<string> coveRoots)
        => coveRoots.FirstOrDefault(root => TreeRootUnder(root) is { } tree
            && PathText.TailBelow(path, tree) is not null);

    public static bool IsInsideATree(string path, IReadOnlyList<string> coveRoots)
        => RootOfTreeHolding(path, coveRoots) is not null;

    /// <summary>
    /// Read from the path alone, so it answers for a path as Whisparr spells it. Null where the
    /// path names no tree, or leaves the one it names.
    /// </summary>
    public static string? FolderHoldingTheTreeIn(string reportedPath)
    {
        var normalized = PathText.Canonicalize(PathText.Normalize(reportedPath));
        var tree = normalized.IndexOf("/" + TreeFolder + "/", StringComparison.OrdinalIgnoreCase);
        return tree > 0 ? normalized[..tree] : null;
    }

    public static string? IgnoreFileIn(string treeRoot)
        => PathText.CandidateUnder(treeRoot, IgnoreFileName);

    private static string? NumberSpelledIn(string name)
    {
        var extension = Path.GetExtension(name);
        var spelled = name[..^extension.Length];
        var divider = spelled.IndexOf('-', StringComparison.Ordinal);
        return extension.Length > 1
            && divider > 0
            && divider < spelled.Length - 1
            && spelled.AsSpan(0, divider).IndexOfAnyExcept(HexDigits) < 0
            && spelled.AsSpan(divider + 1).IndexOfAnyExcept(HexDigits) < 0
                ? spelled[(divider + 1)..]
                : null;
    }

    private static string Spelled(FileIdentity identity)
        => InHex(identity.Volume) + "-" + InHex(identity.Number);

    private static string InHex(ulong number)
        => number.ToString("x", System.Globalization.CultureInfo.InvariantCulture);

    private static string FolderNameFor(string remoteId)
    {
        var replaced = new StringBuilder(remoteId.Length);
        foreach (var character in remoteId)
        {
            replaced.Append(Carried(character) ? character : '-');
        }

        var derived = replaced.ToString();
        var capped = derived.Length > FolderNameCap ? derived[..FolderNameCap] : derived;

        // A name of nothing but dots is the folder itself or the one above it.
        return string.Equals(capped, remoteId, StringComparison.Ordinal) && capped.Trim('.').Length > 0
            ? capped
            : capped + "-" + Marker(remoteId);
    }

    // Over the whole identifier, so two that differ only past the cap are marked differently.
    private static string Marker(string remoteId)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(remoteId)))[..MarkerHexLength];

    private static bool Carried(char character)
        => char.IsAsciiLetterOrDigit(character)
            || character is '.' or '-' or '_';
}
