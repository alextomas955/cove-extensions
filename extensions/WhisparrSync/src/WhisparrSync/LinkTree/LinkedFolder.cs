using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// The files that a scene has in the library and that could be read. <c>All</c> is false where one could not,
/// or where the reading was stopped.
/// </summary>
internal sealed record SceneFilesRead(IReadOnlySet<FileIdentity> Files, bool All);

/// <summary>
/// One scene's folder for links, with the files that the scene has in the library now. A link to any other
/// file is an old one.
/// </summary>
/// <remarks>
/// The number of names does not tell an old link: a torrent or a backup can hold the replaced file under a
/// name of its own, and some network shares report one name for every file. A library file that could not be
/// read is often one that was renamed outside Cove. Its link is current, so a link whose file has another name
/// is then not called old.
/// </remarks>
internal sealed record LinkedFolder(string EntityFolder, SceneFilesRead Library)
{
    internal IEnumerable<(string Name, ProbedLink File)> LinksAmong(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (PathText.CandidateUnder(EntityFolder, name) is { } path
                && TreeLinkPort.Identify(path) is { } file
                && TreePathGuard.IsComposedName(name, file.Identity))
            {
                yield return (name, file);
            }
        }
    }

    internal bool IsOld(ProbedLink file)
        => !Library.Files.Contains(file.Identity) && (Library.All || file.Names <= 1);

    internal IReadOnlyList<(string Name, ProbedLink File)> OldLinks()
        => [.. LinksAmong(TreeLinkPort.NamesIn(EntityFolder)).Where(link => IsOld(link.File))];
}
