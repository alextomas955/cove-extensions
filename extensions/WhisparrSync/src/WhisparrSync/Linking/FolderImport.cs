using WhisparrSync.LinkTree;

namespace WhisparrSync.Linking;

/// <summary>
/// <c>Unanswered</c> is true where Whisparr gave no answer for a file or for an import, <c>Attached</c>
/// where it took a file, and <c>RecordedAlready</c> where it records one that is here, so nothing was sent.
/// <c>HoldsAnOldLink</c> is true where the folder has a link that <see cref="LinkedFolder"/> calls old.
/// </summary>
internal readonly record struct FolderImported(bool Unanswered, bool Attached, bool RecordedAlready = false)
{
    internal bool HoldsAnOldLink { get; init; }
}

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
    // An old link is left out, held or not. The clean-up can remove it, and Whisparr goes on naming its file
    // as heldFile after it imports the new one, until it reads the folder again. So a held file that is left
    // out or gone settles nothing, and every file that Whisparr records is read.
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
        var links = addressed.Links.LinksAmong(names).ToList();
        var old = links.FindAll(link => addressed.Links.IsOld(link.File));
        names.RemoveAll(name => old.Exists(link => link.Name == name));
        links.RemoveAll(old.Contains);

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
                return recorded with { HoldsAnOldLink = old.Count > 0 };
            }
        }

        return await FilesAsync(pass, addressed.OnInstance, entityId, files, ct).ConfigureAwait(false) with
        {
            HoldsAnOldLink = old.Count > 0,
        };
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
