using WhisparrSync.LinkTree;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>
/// <c>Unanswered</c> is true where Whisparr gave no answer for a file or for an import, and
/// <c>Attached</c> where it took a file or had one already.
/// </summary>
internal readonly record struct FolderImported(bool Unanswered, bool Attached);

/// <summary>
/// The files and the entry they go to must be in the one folder. Whisparr copies a file in full
/// where it cannot link it, and reports an import that worked.
/// </summary>
internal static class FolderImport
{
    // Every link Cove made in a scene's own folder is a file of that scene. Whisparr keeps
    // downloads and images of its own there too, and none of those is handed over.
    //
    // heldFile is the name Whisparr already records a file under in this folder. It records one
    // file for an entry, and an import of any file here makes it delete that record, with a history
    // entry and a notification. So a file still there is counted and nothing is sent.
    //
    // A link with no other name is one whose file left the library. Where another link still has
    // its library name, the links without one are left out, held or not. Where none has, the count
    // settles nothing, because some network shares report one name for every file.
    //
    // Whisparr goes on naming a replaced file as heldFile after it imports the new one, because the
    // old link is still on disk. So a held link that is left out settles nothing either, and every
    // file that Whisparr records is read.
    //
    // onlyFile is the one library file to hand over, null for every link. Where Whisparr already
    // records another file that is here, nothing is sent and nothing is counted.
    internal static async Task<FolderImported> SceneFolderAsync(
        LinkPass pass,
        AddressedTree addressed,
        int entityId,
        string? heldFile,
        string? onlyFile,
        CancellationToken ct)
    {
        var linked = new List<string>();
        var inLibrary = new List<string>();
        var names = TreeLinkPort.NamesIn(addressed.EntityFolder).ToList();
        foreach (var (name, file) in ComposedLinks(addressed.EntityFolder, names, onlyFile))
        {
            linked.Add(name);
            if (file.Names > 1)
            {
                inLibrary.Add(name);
            }
        }

        var files = inLibrary.Count > 0 ? inLibrary : linked;
        if (heldFile is not null && names.Contains(heldFile, StringComparer.Ordinal))
        {
            var handsOverHeldFile = files.Contains(heldFile, StringComparer.Ordinal);
            if (onlyFile is not null && !handsOverHeldFile)
            {
                return new FolderImported(Unanswered: false, Attached: true);
            }

            var heldLinkIsLeftOut = !handsOverHeldFile && linked.Contains(heldFile, StringComparer.Ordinal);
            if (await RecordedAlreadyAsync(pass, entityId, files, heldLinkIsLeftOut, ct).ConfigureAwait(false)
                is { } recorded)
            {
                return recorded;
            }
        }

        return await FilesAsync(pass, addressed.OnInstance, entityId, files, ct).ConfigureAwait(false);
    }

    // Null where the files are to be handed over. The files Whisparr records are read only where
    // the one the scene names does not settle it.
    private static async Task<FolderImported?> RecordedAlreadyAsync(
        LinkPass pass,
        int entityId,
        List<string> files,
        bool heldLinkIsLeftOut,
        CancellationToken ct)
    {
        var recordedHere = 1;
        if (heldLinkIsLeftOut || files.Count > 1)
        {
            var answer = pass.Whisparr.Counted(
                await pass.Whisparr.Instance.ReadRecordedFilesAsync(entityId, ct).ConfigureAwait(false));
            if (answer.Value is not { } onRecord)
            {
                pass.Tally.Add(new LinkRun { FilesNotRead = 1 });
                return new FolderImported(answer.NotAnswered, Attached: false);
            }

            recordedHere = files.Count(onRecord.Contains);
        }

        if (heldLinkIsLeftOut && recordedHere == 0)
        {
            return null;
        }

        pass.Tally.Add(new LinkRun { FilesAttached = Math.Max(1, recordedHere) });
        return new FolderImported(Unanswered: false, Attached: true);
    }

    private static IEnumerable<(string Name, ProbedLink File)> ComposedLinks(
        string folder, IReadOnlyList<string> names, string? onlyFile)
    {
        var only = onlyFile is null ? null : TreeLinkPort.Identify(onlyFile);
        foreach (var name in names)
        {
            if (PathText.CandidateUnder(folder, name) is { } path
                && TreeLinkPort.Identify(path) is { } file
                && TreePathGuard.IsComposedName(name, file.Identity)
                && (onlyFile is null || file.Equals(only)))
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
