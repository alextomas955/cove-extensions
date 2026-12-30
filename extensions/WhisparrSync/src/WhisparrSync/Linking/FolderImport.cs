using WhisparrSync.LinkTree;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>
/// <c>Unanswered</c> is true where Whisparr gave no answer for a file or for an import, <c>Attached</c>
/// where it took a file, and <c>RecordedAlready</c> where it records one that is here, so nothing was sent.
/// </summary>
internal readonly record struct FolderImported(bool Unanswered, bool Attached, bool RecordedAlready = false);

/// <summary>
/// The files and the entry they go to must be in the one folder. Whisparr copies a file in full
/// where it cannot link it, and reports an import that worked.
/// </summary>
internal static class FolderImport
{
    // Every link Cove made in a scene's own folder is a file of that scene. Whisparr keeps
    // downloads and images of its own there too, and none of those is handed over.
    //
    // heldFile is the name Whisparr already records a file under in this folder, and null where it records
    // none. An import of a file it records makes it delete that record, with a history entry and a
    // notification. So where that file is still here, nothing is sent.
    //
    // A link with no other name is one whose file left the library. Where another link still has
    // its library name, the links without one are left out, held or not. Where none has, the count
    // settles nothing, because some network shares report one name for every file.
    //
    // The clean-up removes a link that is left out, and Whisparr goes on naming its file as heldFile after
    // it imports the new one, until it reads the folder again. So a held file that is left out or gone
    // settles nothing, and every file that Whisparr records is read.
    //
    // onlyFile is the one library file to hand over, null for every link. Where Whisparr already
    // records another file that is here, nothing is sent and nothing is counted.
    //
    // countsRecorded adds the files that Whisparr had already to the tally. That can take one more read.
    internal static async Task<FolderImported> SceneFolderAsync(
        LinkPass pass,
        AddressedTree addressed,
        int entityId,
        string? heldFile,
        string? onlyFile,
        bool countsRecorded,
        CancellationToken ct)
    {
        var names = TreeLinkPort.NamesIn(addressed.EntityFolder).ToList();
        var links = ComposedLinks(addressed.EntityFolder, names).ToList();
        if (links.Exists(link => link.File.Names > 1))
        {
            var leftTheLibrary = links.FindAll(link => link.File.Names <= 1);
            names.RemoveAll(name => leftTheLibrary.Exists(link => link.Name == name));
            links.RemoveAll(leftTheLibrary.Contains);
        }

        if (onlyFile is not null)
        {
            var only = TreeLinkPort.Identify(onlyFile);
            links.RemoveAll(link => !link.File.Equals(only));
        }

        var files = links.ConvertAll(link => link.Name);
        if (heldFile is not null)
        {
            int? countedAtLeast = (countsRecorded, onlyFile) switch
            {
                (false, _) => null,
                (true, null) => 1,
                _ => 0,
            };
            if (await RecordedAlreadyAsync(pass, entityId, heldFile, names, files, countedAtLeast, ct)
                .ConfigureAwait(false) is { } recorded)
            {
                return recorded;
            }
        }

        return await FilesAsync(pass, addressed.OnInstance, entityId, files, ct).ConfigureAwait(false);
    }

    // Null where the files are to be handed over. The files Whisparr records are read only where the
    // one the scene names does not settle it. here is every name in the folder but the links left out.
    // countedAtLeast is null where nothing is counted.
    private static async Task<FolderImported?> RecordedAlreadyAsync(
        LinkPass pass,
        int entityId,
        string heldFile,
        List<string> here,
        List<string> files,
        int? countedAtLeast,
        CancellationToken ct)
    {
        var heldIsHere = here.Contains(heldFile);
        IReadOnlySet<string> onRecord = new HashSet<string>(StringComparer.Ordinal) { heldFile };
        if (!heldIsHere || (countedAtLeast is not null && files.Count > 1))
        {
            var answer = pass.Whisparr.Counted(
                await pass.Whisparr.Instance.ReadRecordedFilesAsync(entityId, ct).ConfigureAwait(false));
            if (answer.Value is not { } read)
            {
                pass.Tally.Add(new LinkRun { FilesNotRead = 1 });
                return new FolderImported(answer.NotAnswered, Attached: false);
            }

            onRecord = read;
        }

        if (!heldIsHere && !here.Exists(onRecord.Contains))
        {
            return null;
        }

        if (countedAtLeast is { } atLeast)
        {
            pass.Tally.Add(new LinkRun { FilesAttached = Math.Max(atLeast, files.Count(onRecord.Contains)) });
        }

        return new FolderImported(Unanswered: false, Attached: false, RecordedAlready: true);
    }

    private static IEnumerable<(string Name, ProbedLink File)> ComposedLinks(
        string folder, IReadOnlyList<string> names)
    {
        foreach (var name in names)
        {
            if (PathText.CandidateUnder(folder, name) is { } path
                && TreeLinkPort.Identify(path) is { } file
                && TreePathGuard.IsComposedName(name, file.Identity))
            {
                yield return (name, file);
            }
        }
    }

    // Each batch is sent as it is ready, because the reads take long and a stop would lose a folder
    // held back until its last file was read.
    private static async Task<FolderImported> FilesAsync(
        LinkPass pass,
        string onInstance,
        int entityId,
        List<string> fileNames,
        CancellationToken ct)
    {
        var target = pass.Whisparr;
        var filesAttached = 0;
        var filesRefused = 0;
        var notRead = 0;
        var unread = false;

        await foreach (var batch in ImportBatches
            .ComposedAsync(
                onInstance,
                entityId,
                fileNames,
                async (path, readCt) => target.Counted(
                    await target.Instance.ReadFileAsync(path, readCt).ConfigureAwait(false)),
                ct)
            .ConfigureAwait(false))
        {
            notRead += batch.NotRead;
            unread |= batch.Unread;
            if (batch.Entries.Count == 0)
            {
                continue;
            }

            var answer = target.Counted(
                await target.Instance.AttachOwnedFilesAsync(batch.Entries, ct).ConfigureAwait(false));
            if (answer.Taken)
            {
                filesAttached += batch.Entries.Count;
            }
            else
            {
                filesRefused += batch.Entries.Count;
                unread |= answer.NotAnswered;
            }
        }

        pass.Tally.Add(new LinkRun
        {
            FilesAttached = filesAttached,
            FilesRefused = filesRefused,
            FilesNotRead = notRead,
        });
        return new FolderImported(unread, filesAttached > 0);
    }
}
