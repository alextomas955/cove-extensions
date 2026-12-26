using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>Gives Whisparr the files of one folder.</summary>
/// <remarks>What was done goes into the tally of the pass.</remarks>
internal static class FolderImport
{
    // Every link Cove made in a scene's own folder is a file of that scene, so each goes to the one entry
    // named. Whisparr keeps downloads and images of its own there too, and none of those is handed over.
    //
    // heldFile is the name Whisparr already records a file under in this folder. It records one file for
    // an entry, and an import of any file here makes it delete that record, with a history entry and a
    // notification. So a file still there is counted and nothing is sent.
    //
    // A link with no other name is one whose file left the library. Where another link still has its
    // library name, the links without one are left out, held or not. Where none has, the count settles
    // nothing: some network shares report one name for every file.
    //
    // Whisparr goes on naming a replaced file as heldFile after it imports the new one, because the old
    // link is still on disk. So a held link that is left out settles nothing either, and every file that
    // Whisparr records is read.
    //
    // onlyFile is the one library file to hand over, null for every link. Each import replaces the file
    // Whisparr records, so the other links are left out. Where it already records another file that is
    // here, nothing is sent and nothing is counted.
    //
    // Answers whether Whisparr gave no answer for one of the files or for an import.
    internal static async Task<bool> SceneFolderAsync(
        LinkPass pass,
        AddressedTree addressed,
        int entityId,
        string? heldFile,
        string? onlyFile,
        CancellationToken ct)
    {
        var scene = new RegisteredScene(entityId, addressed.OnInstance);
        var linked = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
        var inLibrary = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
        var names = TreeLinkPort.NamesIn(addressed.EntityFolder).ToList();
        foreach (var (name, file) in ComposedLinks(addressed.EntityFolder, names, onlyFile))
        {
            linked[name] = scene;
            if (file.Names > 1)
            {
                inLibrary[name] = scene;
            }
        }

        var files = inLibrary.Count > 0 ? inLibrary : linked;
        if (heldFile is not null && names.Contains(heldFile, StringComparer.Ordinal))
        {
            var handsOverHeldFile = files.ContainsKey(heldFile);
            if (onlyFile is not null && !handsOverHeldFile)
            {
                return false;
            }

            var heldLinkIsLeftOut = !handsOverHeldFile && linked.ContainsKey(heldFile);
            if (await RecordedAlreadyAsync(pass, entityId, files, heldLinkIsLeftOut, ct).ConfigureAwait(false)
                is { } unread)
            {
                return unread;
            }
        }

        return await FilesAsync(pass, addressed.OnInstance, files, ct).ConfigureAwait(false);
    }

    // Null where the files are to be handed over. The scene names one file, so the files Whisparr records
    // are read only where that one does not settle it.
    private static async Task<bool?> RecordedAlreadyAsync(
        LinkPass pass,
        int entityId,
        Dictionary<string, RegisteredScene> files,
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
                return answer.NotAnswered;
            }

            recordedHere = files.Keys.Count(onRecord.Contains);
        }

        if (heldLinkIsLeftOut && recordedHere == 0)
        {
            return null;
        }

        pass.Tally.Add(new LinkRun { FilesAttached = Math.Max(1, recordedHere) });
        return false;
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

    // The files of one folder, by name, each with the entry it belongs to. The caller settles which entry
    // that is: Whisparr reads a studio and a date out of a file name, so it attaches nothing from a
    // library whose names it cannot parse.
    //
    // Each batch is sent as it is ready. The reads take long, and a stop would lose a folder held back
    // until its last file was read.
    //
    // Answers whether Whisparr gave no answer for a file or for an import.
    internal static async Task<bool> FilesAsync(
        LinkPass pass,
        string onInstance,
        IReadOnlyDictionary<string, RegisteredScene> identified,
        CancellationToken ct)
    {
        var target = pass.Whisparr;
        var filesAttached = 0;
        var filesRefused = 0;
        var leftUnderAnotherRoot = 0;
        var notRead = 0;
        var unread = false;

        await foreach (var batch in ImportBatches
            .ComposedAsync(
                onInstance,
                identified,
                [.. pass.InstanceRoots.Select(root => root.Path)],
                async (path, readCt) => target.Counted(
                    await target.Instance.ReadFileAsync(path, readCt).ConfigureAwait(false)),
                ct)
            .ConfigureAwait(false))
        {
            leftUnderAnotherRoot += batch.LeftUnderAnotherRoot;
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
            FoldersRefused = filesAttached == 0 && filesRefused > 0 ? 1 : 0,
            EntriesLeftUnderAnotherRoot = leftUnderAnotherRoot,
            FilesAttached = filesAttached,
            FilesRefused = filesRefused,
            FilesNotRead = notRead,
        });
        return unread;
    }
}
