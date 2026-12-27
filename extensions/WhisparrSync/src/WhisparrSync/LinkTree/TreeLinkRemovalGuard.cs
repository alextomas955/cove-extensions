using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>Why one name in a scene's folder was left where it is.</summary>
internal enum TreeNameKept
{
    /// <summary>This extension did not compose the name, so the file is somebody else's.</summary>
    NotComposedHere,

    /// <summary>The file still answers to another name, so removing this one would free nothing.</summary>
    StillNamedElsewhere,

    /// <summary>The file was written more recently than the settle window.</summary>
    WaitingToSettle,

    /// <summary>The name is not directly inside the scene's own folder.</summary>
    OutsideTheEntityFolder,

    /// <summary>Nothing could be read at the name.</summary>
    IdentityCouldNotBeRead,
}

/// <summary>Whether one name in a scene's folder may be removed.</summary>
/// <remarks>
/// Removing a name frees the file's bytes once it is the last one, so this is the only check in
/// this product whose wrong answer destroys a reader's media. It rests on one rule: a name this
/// extension did not compose is never removed.
/// <para>
/// That rule is load-bearing because this extension only ever makes second names. Every name it
/// writes is another name for a file the library already holds, so removing one can only take back
/// something it added. A name it did not write is somebody else's, and in this folder it is that
/// file's only copy: the host's scan is kept out of the tree by design, so a file put here by
/// anything else has no library row, never pairs with one, and stays unpaired however long it sits.
/// </para>
/// <para>
/// The question is answerable from the name alone because a link is spelled for the identity of the
/// file it points at, and nothing else in the folder carries its own identity as its name. A file
/// the instance downloaded here keeps the name the instance gave it, and a file a reader dropped
/// here keeps theirs.
/// </para>
/// <para>
/// Whether the library still holds the file is the name count from the same reading: a link this
/// extension composed has the library's own name beside it while the library holds the file, and
/// only itself when it does not.
/// </para>
/// </remarks>
internal static class TreeLinkRemovalGuard
{
    /// <summary>How long after a file's content was last written its name in the tree is left alone.</summary>
    /// <remarks>
    /// It keeps the name of a file that was written a moment ago, whose library row may not be there
    /// yet. A library name that was deleted does not start the wait again, because a delete writes
    /// nothing to the file.
    /// <para>
    /// It is not what protects a file the instance has just downloaded, and it could not be. A restart
    /// or a backed-up queue delays a delivery for longer than any time a constant could name. A download
    /// is safe because its name is not one this extension composed, which is true at every age.
    /// </para>
    /// </remarks>
    private static readonly TimeSpan SettleWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// Why <paramref name="namePath"/> in <paramref name="entityFolder"/> is kept, or null where it may
    /// be removed.
    /// </summary>
    /// <remarks>
    /// <paramref name="read"/> is the identity read at the name itself, null where nothing could be
    /// read there. The caller decides only after the run read the library to the end.
    /// <paramref name="now"/> is the run's own clock reading, taken once for the folder.
    /// </remarks>
    /// <exception cref="ArgumentException">Either path argument is blank.</exception>
    internal static TreeNameKept? Decide(
        string entityFolder,
        string namePath,
        ProbedLink? read,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(namePath);

        if (NameDirectlyIn(entityFolder, namePath) is not { } name)
        {
            return TreeNameKept.OutsideTheEntityFolder;
        }

        if (read is not { } file)
        {
            return TreeNameKept.IdentityCouldNotBeRead;
        }

        if (!TreePathGuard.IsComposedName(name, file.Identity))
        {
            return TreeNameKept.NotComposedHere;
        }

        // Another name is the library's own, which a rename on either side and a move within one drive
        // both leave behind, or a link in another folder. IsLeftBehind decides about the second.
        if (file.Names > 1)
        {
            return TreeNameKept.StillNamedElsewhere;
        }

        return now - file.Changed < SettleWindow
            ? TreeNameKept.WaitingToSettle
            : null;
    }

    /// <summary>
    /// Whether <paramref name="namePath"/> in <paramref name="oldFolder"/>, a folder the scene is no longer
    /// linked in, is a second link to a file that has one where the scene is linked now.
    /// </summary>
    /// <remarks>
    /// <paramref name="linkedNow"/> is the files with a link in the folder the scene is linked in now.
    /// Three names are that link, this one and the library's own. With two, both paths can lead to one
    /// folder, and the name would be the link itself.
    /// </remarks>
    /// <exception cref="ArgumentException">Either path argument is blank.</exception>
    internal static bool IsLeftBehind(
        string oldFolder, string namePath, ProbedLink? read, IReadOnlySet<FileIdentity> linkedNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(oldFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(namePath);

        return NameDirectlyIn(oldFolder, namePath) is { } name
            && read is { Names: > 2 } file
            && TreePathGuard.IsComposedName(name, file.Identity)
            && linkedNow.Contains(file.Identity);
    }

    // The scene's folder itself, the tree root above it, another scene's folder and anything nested
    // below this one all answer null. A name is one segment directly inside the folder and nothing
    // else, which is what the listing this is driven from answers with.
    private static string? NameDirectlyIn(string entityFolder, string namePath)
        => PathText.TailBelow(namePath, entityFolder) is { Length: > 0 } tail
            && !tail.Contains('/', StringComparison.Ordinal)
                ? tail
                : null;
}
