using System.Text.Json.Nodes;
using WhisparrSync.Paths;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    /// <summary>
    /// The quality and the languages an import sends back. Whisparr opens the file to read them, so
    /// ask about one file per call: several in one request cost the sum, and one slow file would
    /// lose them all.
    /// </summary>
    // The parameter is named for a folder and takes one file's path too. The same route's POST
    // takes the quality off the name alone, and records a file whose name states none as the lowest
    // one. Naming the scene here would make Whisparr ignore the path and answer with the scene's
    // whole folder.
    //
    // Sent with the longer time limit, because reading a large file takes longer than the ordinary
    // one.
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

    /// <summary>
    /// Every file Whisparr records under its scene <paramref name="entityId"/>. The scene's own row
    /// names only one, and goes on naming the first where Whisparr imported a second beside it.
    /// </summary>
    public async Task<WhisparrAnswer<IReadOnlySet<string>>> ReadRecordedFilesAsync(
        int entityId, CancellationToken ct)
        => await ReadFileRecordsAsync<IReadOnlySet<string>>(
            entityId,
            body => WhisparrPayloadReader.ArrayIn(body)
                ?.OfType<JsonObject>()
                .Select(row => WhisparrPayloadReader.Text(row, "relativePath"))
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal),
            ct).ConfigureAwait(false);

    private async Task<WhisparrAnswer<T>> ReadFileRecordsAsync<T>(
        int entityId, Func<string, T?> read, CancellationToken ct)
        where T : class
        => (await GeneratedReadAsync(
                (WhisparrApi.MovieFileApi api) => api.GetMoviefileAsync(
                    movieId: new List<int> { entityId }, cancellationToken: ct),
                ct).ConfigureAwait(false))
            .Read(read);

    /// <summary>
    /// The quality of each file must be what <see cref="ReadFileAsync"/> answered. Whisparr records a
    /// file without one as of an unknown quality.
    /// </summary>
    public async Task<WhisparrAnswer> AttachOwnedFilesAsync(
        IReadOnlyList<FileToAttach> files, CancellationToken ct)
        => await GeneratedCommandAsync(WhisparrBodyProjector.AttachFiles(files), ct).ConfigureAwait(false);

    /// <summary>
    /// The file as Whisparr lists it in its folder. Whisparr answers an empty listing for a path it
    /// cannot open.
    /// </summary>
    public Task<WhisparrAnswer<InstanceFile>> ReadInstanceFileAsync(string path, CancellationToken ct)
    {
        // The folder keeps the separator at its end. Without one Whisparr answers for a folder that is
        // not there with the files of the folder above it.
        var folder = path[..(path.LastIndexOfAny(['/', '\\']) + 1)];
        var asked = PathText.Normalize(path);

        return RowsAsync(
            $"{FilesystemPath}?path={Uri.EscapeDataString(folder)}&includeFiles=true&allowFoldersWithoutTrailingSlashes=true",
            (answer, token) => ListedRows.In(answer, "files", token),
            async rows =>
            {
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (WhisparrPayloadReader.Text(row, "path") is { } listed
                        && string.Equals(PathText.Normalize(listed), asked, StringComparison.OrdinalIgnoreCase))
                    {
                        return new InstanceFile(IsThere: true, WhisparrPayloadReader.WholeNumber(row, "size"));
                    }
                }

                return new InstanceFile(IsThere: false, Size: null);
            },
            RequestLost("a folder of the library"),
            WhisparrTransport.LibraryReadTimeout,
            ct);
    }
}
