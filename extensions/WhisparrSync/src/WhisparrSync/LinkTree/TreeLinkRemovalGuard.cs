using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

internal enum TreeNameKept
{
    /// <summary>
    /// This extension did not compose the name, so the file belongs to someone else.
    /// </summary>
    NotComposedHere,

    /// <summary>The file has another name, so removing this one would free nothing.</summary>
    StillNamedElsewhere,

    /// <summary>
    /// Every name of the file is a link of this scene, so the library has none. The links may go once no
    /// video in Cove has the scene.
    /// </summary>
    NamedByItsSceneAlone,

    WaitingToSettle,

    OutsideTheEntityFolder,

    IdentityCouldNotBeRead,
}

/// <summary>
/// Whether one name in a scene's folder may be removed. A wrong answer here destroys a user's
/// media.
/// </summary>
/// <remarks>
/// A name this extension did not compose is never removed. Every name it composes is a second name
/// for a file the library holds, so removing one takes back only what it added. Any other name can
/// be that file's only one, and Cove never finds a file here, because its scan is kept out of the
/// tree.
/// <para>
/// The name alone tells the two apart: a link is named for the identity of the file it points at. A
/// file Whisparr downloaded here, or the user put here, keeps the name it was given.
/// </para>
/// <para>
/// Whether the library still holds the file is the count of names in the same reading.
/// </para>
/// </remarks>
internal static class TreeLinkRemovalGuard
{
    /// <summary>
    /// Keeps the name of a file written a moment ago, whose library row may not be there yet.
    /// </summary>
    /// <remarks>
    /// It does not protect a file Whisparr has just downloaded, because a delivery can be delayed
    /// for longer than any constant. That file is safe because this extension did not compose its
    /// name. A deleted library name does not start the wait again, because a delete writes nothing
    /// to the file.
    /// </remarks>
    private static readonly TimeSpan SettleWindow = TimeSpan.FromHours(1);

    /// <summary>Null where nothing about the file speaks against removing the name. Whether the scene
    /// still needs it is for <see cref="TreeSweepStep"/> to decide.</summary>
    /// <remarks><paramref name="read"/> is the identity read at the name itself, null where nothing
    /// was. <paramref name="linksOfTheScene"/> is how many links to the file the scene has in all its
    /// folders. A link counted twice stands for the library's own name, so each folder has to be counted
    /// once.</remarks>
    internal static TreeNameKept? Decide(
        string entityFolder,
        string namePath,
        ProbedLink? read,
        DateTimeOffset now,
        int linksOfTheScene = 1)
    {
        if (NameDirectlyIn(entityFolder, namePath) is not { } name)
        {
            return TreeNameKept.OutsideTheEntityFolder;
        }

        if (read is not { } file)
        {
            return TreePathGuard.HasTheFormOfALink(name)
                ? TreeNameKept.IdentityCouldNotBeRead
                : TreeNameKept.NotComposedHere;
        }

        if (!TreePathGuard.IsComposedName(name, file.Identity))
        {
            return TreeNameKept.NotComposedHere;
        }

        // The other name is the library's own, or a link of another scene. Two scenes linked to one file
        // keep each other's links, because nothing at either name says that the other one is not the
        // library's.
        if (file.Names > 1 && file.Names != linksOfTheScene)
        {
            return TreeNameKept.StillNamedElsewhere;
        }

        if (now - file.Changed < SettleWindow)
        {
            return TreeNameKept.WaitingToSettle;
        }

        return file.Names > 1 ? TreeNameKept.NamedByItsSceneAlone : null;
    }

    /// <summary>
    /// Whether <paramref name="namePath"/> in <paramref name="oldFolder"/>, a folder the scene is
    /// no longer linked in, is a second link to a file that has one where the scene is linked now.
    /// </summary>
    /// <remarks>
    /// <paramref name="linkedNow"/> is the files with a link in the folder in use. Those two links
    /// are two names, so a file with no third one has no name in the library. The count does not
    /// show that the two folders differ, so the caller must never pass the folder in use as
    /// <paramref name="oldFolder"/>.
    /// </remarks>
    internal static bool IsLeftBehind(
        string oldFolder, string namePath, ProbedLink? read, IReadOnlySet<FileIdentity> linkedNow)
        => NameDirectlyIn(oldFolder, namePath) is { } name
            && read is { Names: > 2 } file
            && TreePathGuard.IsComposedName(name, file.Identity)
            && linkedNow.Contains(file.Identity);

    // Null for the folder itself, anything above or beside it, and anything nested below it.
    private static string? NameDirectlyIn(string entityFolder, string namePath)
        => PathText.TailBelow(namePath, entityFolder) is { Length: > 0 } tail
            && !tail.Contains('/', StringComparison.Ordinal)
                ? tail
                : null;
}
