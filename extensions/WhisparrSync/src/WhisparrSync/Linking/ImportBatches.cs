using System.Runtime.CompilerServices;
using WhisparrSync.Addressing;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>
/// <c>Entries</c> is empty where every file was left out. <c>Unread</c> is a file Whisparr gave no
/// answer about, which a later try may get.
/// </summary>
internal sealed record ImportBatch(
    IReadOnlyList<FileToAttach> Entries, int NotRead, bool Unread);

/// <summary>
/// The setup check reads Whisparr's hard-link setting before a run starts, so it is not read here.
/// </summary>
internal static class ImportBatches
{
    // Each read before an import takes about a second. A folder of a few thousand files in one
    // import would show nothing until its last read, and a stop would lose all of it.
    internal const int FilesAttachedAtOnce = 100;

    // Composed from the files the library has. Whisparr answers a folder listing only once it has
    // parsed every entry, and it also lists files Cove did not link.
    //
    // Whisparr records a file that is sent without a quality as of an unknown one, and can then
    // download its scene again. So a file it reads no quality for is counted and left out.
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
