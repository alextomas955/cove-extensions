using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The reads a linking run takes before it acts, and the submit that attaches what it composed.
internal sealed partial class WhisparrInstance
{
    /// <summary>What the instance reads out of the file at <paramref name="path"/>.</summary>
    /// <remarks>
    /// The quality and the languages an import must carry come from here rather than from anything
    /// composed locally. The instance opens the file and reads its picture size, so a file whose
    /// name states no quality is read by what it holds, as on the instance's own imports.
    /// <para>
    /// One file per call. The instance opens each file it is asked about and reads it, and a request
    /// covering several costs the sum of them, so one slow file would carry the rest of the request
    /// past the budget and lose their readings with it.
    /// </para>
    /// </remarks>
    // The parameter is named for a folder and takes one file's path too. The same route's POST looks
    // like a reading of one file and takes the quality off the name alone, which records a file
    // whose name states none as the lowest one. Naming the scene here would make the instance ignore
    // the path and answer with the scene's whole folder.
    //
    // Sent under the library budget: the instance opens the file and reads it, which on a large one
    // runs past the ordinary budget.
    public async Task<WhisparrAnswer<FileReading>> ReadFileAsync(string path, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return (await GeneratedReadAsync(
                (WhisparrApi.ManualImportApi api) => api.GetManualimportAsync(
                    folder: path, filterExistingFiles: false, cancellationToken: ct),
                ct,
                WhisparrTransport.LibraryReadTimeout).ConfigureAwait(false))
            .Read(FileReading.In);
    }

    /// <summary>Every file the instance records under its scene <paramref name="entityId"/>.</summary>
    /// <remarks>
    /// The scene's own row names one file. An instance that imported a second file beside one still
    /// on disk records both, and the scene's row goes on naming the first.
    /// </remarks>
    public async Task<WhisparrAnswer<IReadOnlySet<string>>> ReadRecordedFilesAsync(
        int entityId, CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.MovieFileApi api) => api.GetMoviefileAsync(
                    movieId: new List<int> { entityId }, cancellationToken: ct),
                ct).ConfigureAwait(false))
            .Read<IReadOnlySet<string>>(body => WhisparrPayloadReader.ArrayIn(body)
                ?.OfType<JsonObject>()
                .Select(row => WhisparrPayloadReader.Text(row, "relativePath"))
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal));

    /// <summary>Attaches the files <paramref name="files"/> describes to what the instance holds.</summary>
    /// <remarks>
    /// Each row names the instance's own entry by id. Its quality and languages are what
    /// <see cref="ReadFileAsync"/> answered for that file, never composed: the instance refuses a row
    /// missing either. Sent once, like every acting request.
    /// </remarks>
    public async Task<WhisparrAnswer> AttachOwnedFilesAsync(
        IReadOnlyList<FileToAttach> files, CancellationToken ct)
        => await GeneratedCommandAsync(WhisparrBodyProjector.AttachFiles(files), ct).ConfigureAwait(false);

    /// <summary>What the instance reports at <paramref name="directory"/>, files included.</summary>
    /// <remarks>
    /// A path the instance cannot open answers an empty listing rather than a failure, so the
    /// question has a definitive yes or no. <paramref name="directory"/> reaches the instance as a
    /// query value, as the directory itself whether or not its spelling carries a trailing
    /// separator, and can never change which route is issued.
    /// <para>
    /// An answer's row count grows with the directory, so a caller reads one directory at a time and
    /// reduces each answer rather than accumulating it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is blank.</exception>
    public async Task<WhisparrAnswer<IReadOnlyList<InstanceFile>>> ReadInstanceFolderAsync(string directory, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var asDirectory = WithTrailingSeparator(directory);

        return (await GeneratedReadAsync(
                (WhisparrApi.FileSystemApi api) => api.GetFilesystemAsync(
                    path: asDirectory,
                    includeFiles: true,
                    allowFoldersWithoutTrailingSlashes: true,
                    cancellationToken: ct),
                ct,
                about: "a folder of the library").ConfigureAwait(false))
            .Read<IReadOnlyList<InstanceFile>>(body => WhisparrPayloadReader.ObjectIn(body)?["files"] is JsonArray files
                ? [.. files.OfType<JsonObject>().Select(InstanceFile.In).OfType<InstanceFile>()]
                : null);
    }

    // Without a trailing separator the instance reads the spelling as a partial name and answers
    // the names its parent holds that start with it. The separator already in the spelling is the
    // one appended, so a path rooted on a drive letter keeps its own.
    private static string WithTrailingSeparator(string directory)
    {
        if (directory.EndsWith('/') || directory.EndsWith('\\'))
        {
            return directory;
        }

        return directory + (directory.Contains('\\') ? '\\' : '/');
    }
}
