using System.Runtime.CompilerServices;
using WhisparrSync.Addressing;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>The files one import carries, and what was left out on the way to them.</summary>
/// <remarks>
/// <c>Entries</c> is empty where every file was left out. <c>Unread</c> is a file Whisparr gave no answer
/// about, which a later try may get.
/// </remarks>
internal sealed record ImportBatch(
    IReadOnlyList<FileToAttach> Entries, int NotRead, bool Unread);

/// <summary>Composes the imports that give Whisparr the files of one folder.</summary>
/// <remarks>
/// The hard-link setting of Whisparr is read by the setup check before a run starts, and a run whose check
/// is not ready never gets here.
/// </remarks>
internal static class ImportBatches
{
    // Each read before an import takes about a second. A folder of a few thousand files in one import
    // would show nothing until its last read, and a stop would lose all of it.
    internal const int FilesAttachedAtOnce = 100;

    // Composed from the files the library has and not from a listing of the folder. Whisparr answers a
    // listing only once it has parsed every entry, and it answers about files the reader does not own.
    //
    // The quality and the languages are Whisparr's own reading of each file. It refuses an import without
    // them, so a file it reads no quality for is counted and left out.
    internal static async IAsyncEnumerable<ImportBatch> ComposedAsync(
        string instanceFolder,
        int entityId,
        IEnumerable<string> fileNames,
        Func<string, CancellationToken, Task<WhisparrAnswer<FileReading>>> readFile,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var folderName = PathText.LeafOf(instanceFolder);
        var files = new List<FileToAttach>();
        var notRead = 0;
        var unread = false;
        foreach (var fileName in fileNames)
        {
            ct.ThrowIfCancellationRequested();

            if (PathText.CandidateUnder(instanceFolder, fileName) is not { } candidate)
            {
                continue;
            }

            var path = FolderAgreement.AsTheInstanceSpells(candidate);
            var read = await readFile(path, ct).ConfigureAwait(false);
            if (read.Value is not { } stated)
            {
                notRead++;
                unread |= read.NotAnswered;
                continue;
            }

            files.Add(new FileToAttach(path, folderName, entityId, stated));
            if (files.Count < FilesAttachedAtOnce)
            {
                continue;
            }

            yield return new ImportBatch(files, notRead, unread);
            files = [];
            notRead = 0;
            unread = false;
        }

        if (files.Count > 0 || notRead > 0)
        {
            yield return new ImportBatch(files, notRead, unread);
        }
    }
}
