using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using WhisparrSync.Import;

namespace WhisparrSync.Linking;

/// <summary>Where a tree, an entity's folder inside it and one link name are.</summary>
/// <remarks>
/// A link is named after the identity of the file it points at rather than after that file's own
/// name, and two things follow that the rest of this capability depends on.
/// <para>
/// The name a library file's link should have is computable from that file alone, so a pass asks
/// about one name instead of holding a folder's contents to search it. A rename on either side
/// leaves the name alone, because a rename does not change the identity, so one file never
/// collects a second link.
/// </para>
/// <para>
/// Whether a name in an entity folder is one this extension composed is answerable from that name
/// and the file at it alone. The spelling ends in the file's number, and a file put there by
/// anything else does not carry its own number as its name. That is the question a removal turns
/// on.
/// </para>
/// <para>
/// The extension of the library file is carried onto the link, because it is what makes the name a
/// media file to both products, and it is the only part of a link name that is not the identity. A
/// library file that later changes extension gains a second name under the new one and keeps the
/// first: both are names for one file and neither is a second set of the bytes.
/// </para>
/// <para>
/// Pure, and performs no I/O. Every path is composed through <see cref="PathCandidateGuard"/>, so a
/// composition that would leave the folder it was built under answers null here as it does there.
/// </para>
/// </remarks>
public static class TreePathGuard
{
    internal const string TreeFolder = ".wsync";

    // The host's scan honours this file in any directory and applies it to everything below it.
    internal const string IgnoreFileName = ".coveignore";

    // Long enough for the identifiers either metadata source issues, short enough to leave room under the
    // path length a filesystem will take.
    private const int FolderNameCap = 64;

    private const int MarkerHexLength = 8;

    private static readonly SearchValues<char> HexDigits =
        SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>Where the tree sits under <paramref name="coveRoot"/>.</summary>
    /// <remarks>Null where the composition would leave the library root.</remarks>
    /// <exception cref="ArgumentException"><paramref name="coveRoot"/> is blank.</exception>
    public static string? TreeRootUnder(string coveRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);

        return PathCandidateGuard.CandidateUnder(coveRoot, TreeFolder);
    }

    /// <summary>Where the entity <paramref name="remoteId"/> names keeps its links.</summary>
    /// <remarks>
    /// The folder name is the identifier with every character a folder name should not carry
    /// replaced, capped, and marked with a short digest of the identifier wherever the result is
    /// not the identifier itself. Two identifiers therefore never share a folder, which they must
    /// not: entities sharing one would attach each other's files. Null where the composition would
    /// leave the tree.
    /// </remarks>
    /// <exception cref="ArgumentException">Either argument is blank.</exception>
    public static string? EntityFolderIn(string treeRoot, string remoteId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(treeRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(remoteId);

        return PathCandidateGuard.CandidateUnder(treeRoot, FolderNameFor(remoteId));
    }

    /// <summary>What the link to <paramref name="libraryFilePath"/> is called in <paramref name="entityFolder"/>.</summary>
    /// <remarks>Null where the composition would leave the folder.</remarks>
    /// <exception cref="ArgumentException">Either path argument is blank.</exception>
    public static string? LinkPathIn(
        string entityFolder, FileIdentity identity, string libraryFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryFilePath);

        return PathCandidateGuard.CandidateUnder(
            entityFolder,
            Spelled(identity) + Path.GetExtension(PathCandidateGuard.Normalize(libraryFilePath)));
    }

    /// <summary>
    /// <paramref name="name"/> with the spelling of <paramref name="identity"/> added before its
    /// extension, for a library name that another file already holds.
    /// </summary>
    /// <remarks>
    /// The same file always gets the same name, so a second delivery of one file finds its own
    /// bytes there. The name keeps the reader's name in front, so it is never a composed name.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    public static string NameBesideAnother(string name, FileIdentity identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var extension = Path.GetExtension(name);
        return name[..^extension.Length] + " (" + Spelled(identity) + ")" + extension;
    }

    /// <summary>Whether <paramref name="name"/> is one this extension composed for <paramref name="identity"/>.</summary>
    /// <remarks>
    /// <paramref name="identity"/> is the identity of the file the name actually holds, read at the
    /// name itself. A name whose spelling is any other file's identity, or no identity at all, is
    /// something else's and is never removed.
    /// <para>
    /// Only the file number is compared. Some filesystems report a new volume number after a
    /// restart, so a link made before it spells a volume its file no longer reports.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    public static bool IsComposedName(string name, FileIdentity identity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var extension = Path.GetExtension(name);
        var spelled = name[..^extension.Length];
        var divider = spelled.IndexOf('-', StringComparison.Ordinal);
        return extension.Length > 1
            && divider > 0
            && spelled.AsSpan(0, divider).IndexOfAnyExcept(HexDigits) < 0
            && string.Equals(
                spelled[(divider + 1)..], InHex(identity.Number), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Which of <paramref name="coveRoots"/> keeps the tree <paramref name="path"/> sits in.</summary>
    /// <remarks>
    /// Null where the path is in no tree. A tree is at the top of a library root and nowhere else,
    /// so a library folder merely named like one is not a tree, and a root nested inside another
    /// keeps a tree of its own that the outer root's is not a prefix of.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="coveRoots"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
    public static string? RootOfTreeHolding(string path, IReadOnlyList<string> coveRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(coveRoots);

        return coveRoots
            .Where(root => !string.IsNullOrWhiteSpace(root))
            .FirstOrDefault(root => TreeRootUnder(root) is { } tree
                && PathCandidateGuard.TailBelow(path, tree) is not null);
    }

    /// <summary>Whether <paramref name="path"/> sits inside a tree under one of <paramref name="coveRoots"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="coveRoots"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
    public static bool IsInsideATree(string path, IReadOnlyList<string> coveRoots)
        => RootOfTreeHolding(path, coveRoots) is not null;

    /// <summary>The folder holding the tree <paramref name="reportedPath"/> names, as the reporter spells it.</summary>
    /// <remarks>
    /// Read from the path alone, so it answers for another system's view of a library root this
    /// process cannot see. Null where the path names no tree, or leaves the one it names.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="reportedPath"/> is null.</exception>
    public static string? FolderHoldingTheTreeIn(string reportedPath)
    {
        ArgumentNullException.ThrowIfNull(reportedPath);

        var normalized = PathCandidateGuard.Canonicalize(PathCandidateGuard.Normalize(reportedPath));
        var tree = normalized.IndexOf("/" + TreeFolder + "/", StringComparison.OrdinalIgnoreCase);
        return tree > 0 ? normalized[..tree] : null;
    }

    /// <summary>Where the file keeping the host's own scan out of <paramref name="treeRoot"/> sits.</summary>
    /// <remarks>Null where the composition would leave the tree.</remarks>
    /// <exception cref="ArgumentException"><paramref name="treeRoot"/> is blank.</exception>
    public static string? IgnoreFileIn(string treeRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(treeRoot);

        return PathCandidateGuard.CandidateUnder(treeRoot, IgnoreFileName);
    }

    // A file number means nothing without the volume it is on, so both halves are spelled.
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

        // A name of nothing but dots is the folder itself or the one above it, which would leave an
        // entity's links loose in the tree where nothing says whose they are. Marked like any other
        // name that is not its identifier.
        return string.Equals(capped, remoteId, StringComparison.Ordinal) && capped.Trim('.').Length > 0
            ? capped
            : capped + "-" + Marker(remoteId);
    }

    // Over the whole identifier rather than the capped spelling, so two identifiers that differ
    // only past the cap are marked differently.
    private static string Marker(string remoteId)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(remoteId)))[..MarkerHexLength];

    private static bool Carried(char character)
        => char.IsAsciiLetterOrDigit(character)
            || character is '.' or '-' or '_';
}
