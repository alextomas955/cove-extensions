using WhisparrSync.Paths;

namespace WhisparrSync.LinkTree;

/// <summary>
/// The files that a scene has in the library and that could be read. <c>All</c> is false where one could not,
/// or where the reading was stopped.
/// </summary>
internal sealed record SceneFilesRead(IReadOnlySet<FileIdentity> Files, bool All);

/// <summary>
/// One scene's folder for links. <c>OldLinks</c> has the links to files that the scene no longer has in the
/// library.
/// </summary>
/// <remarks>
/// Only a link that was there before the library was read can be an old one. Another job can link a file that
/// came into the library after that.
/// <para>
/// The number of names does not tell an old link: a torrent or a backup can hold the replaced file under a
/// name of its own, and some network shares report one name for every file. A library file that could not be
/// read is often one that was renamed outside Cove. Its link is current, so a link whose file has another name
/// is then not called old.
/// </para>
/// </remarks>
internal sealed record LinkedFolder(string EntityFolder, IReadOnlyList<(string Name, ProbedLink File)> OldLinks)
{
    // TreeSweepStep.Folders never finds these, because the other name can be the library's own.
    internal int OldLinksWithAnotherName => OldLinks.Count(link => link.File.Names > 1);

    // Every other name in the folder now, a file that Whisparr put there included.
    internal IEnumerable<string> OtherNames()
        => TreeLinkPort.NamesIn(EntityFolder)
            .Except(OldLinks.Select(link => link.Name), StringComparer.Ordinal);

    internal static LinkedFolder Compare(
        string entityFolder, IReadOnlyList<string> namesBefore, SceneFilesRead library)
        => new(
            entityFolder,
            [.. LinksAmong(entityFolder, namesBefore).Where(link =>
                !library.Files.Contains(link.File.Identity) && (library.All || link.File.Names <= 1))]);

    internal static IEnumerable<(string Name, ProbedLink File)> LinksAmong(
        string entityFolder, IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (PathText.CandidateUnder(entityFolder, name) is { } path
                && TreeLinkPort.Identify(path) is { } file
                && TreePathGuard.IsComposedName(name, file.Identity))
            {
                yield return (name, file);
            }
        }
    }
}
