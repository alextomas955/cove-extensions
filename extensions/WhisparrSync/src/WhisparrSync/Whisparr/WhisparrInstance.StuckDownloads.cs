using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    // Whisparr cuts the list at the page size with no word of it, and has no filter for the import
    // step. The rows are read one at a time, so a long answer costs no memory.
    private const string FinishedDownloads =
        "api/v5/queue?page=1&pageSize=100000&status=completed&includeUnknownMovieItems=true"
            + "&sortKey=added&sortDirection=ascending";

    private const string WithScenes = "&includeMovie=true";

    /// <summary>The finished downloads that wait for the user.</summary>
    public async Task<WhisparrAnswer<int?>> CountStuckDownloadsAsync(CancellationToken ct)
        => (await StuckRowsAsync(FinishedDownloads, keep: 0, ct).ConfigureAwait(false))
            .Read<int?>(rows => rows.Count);

    /// <summary>The same, and the first <paramref name="keep"/> of them with their scenes.</summary>
    public Task<WhisparrAnswer<StuckRows>> ReadStuckDownloadsAsync(int keep, CancellationToken ct)
        => StuckRowsAsync(FinishedDownloads + WithScenes, keep, ct);

    /// <summary>
    /// Empty where the download no longer waits. Whisparr has one row for a download, however many files
    /// are in it.
    /// </summary>
    public Task<WhisparrAnswer<StuckRows>> ReadStuckDownloadAsync(string downloadId, CancellationToken ct)
        => QueueRowsAsync(
            FinishedDownloads + WithScenes,
            async rows =>
            {
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (StuckRow.In(row) is { } stuck && stuck.DownloadId == downloadId)
                    {
                        return new StuckRows(1, [stuck]);
                    }
                }

                return new StuckRows(0, []);
            },
            ct);

    /// <summary>
    /// What Whisparr would import the files of a download as, and what it has against it. Whisparr opens
    /// each file to answer.
    /// </summary>
    /// <remarks>
    /// Where the name of the file says no scene, Whisparr answers the one it downloaded the file for. So
    /// the answer never proves that the file is that scene.
    /// </remarks>
    public async Task<WhisparrAnswer<DownloadedFiles>> ReadDownloadedFilesAsync(
        string downloadId, CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.ManualImportApi api) => api.GetManualimportAsync(
                    downloadId: downloadId, filterExistingFiles: false, cancellationToken: ct),
                ct,
                WhisparrTransport.LibraryReadTimeout,
                about: "the files of a finished download").ConfigureAwait(false))
            .Read(DownloadedFiles.In);

    /// <summary>
    /// Whisparr checks nothing again when it runs this, and replaces a file the scene has. So
    /// <paramref name="file"/> must come from a <see cref="ReadDownloadedFilesAsync"/> made just before.
    /// </summary>
    public async Task<WhisparrAnswer> ImportDownloadAsync(
        string downloadId, int sceneId, JsonObject file, CancellationToken ct)
        => await GeneratedCommandAsync(WhisparrBodyProjector.ImportDownload(downloadId, sceneId, file), ct)
            .ConfigureAwait(false);

    /// <summary>Whether a scene has a file. <paramref name="sceneId"/> is Whisparr's own.</summary>
    public async Task<WhisparrAnswer<bool?>> ReadSceneHasFileAsync(int sceneId, CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.MovieApi api) => api.GetMovieByIdAsync(
                    sceneId.ToString(CultureInfo.InvariantCulture), ct),
                ct)
            .ConfigureAwait(false))
            .Read<bool?>(body => WhisparrPayloadReader.ObjectIn(body) is { } scene
                ? WhisparrPayloadReader.PositiveId(scene, "movieFileId") is not null
                : null);

    private Task<WhisparrAnswer<StuckRows>> StuckRowsAsync(string path, int keep, CancellationToken ct)
        => QueueRowsAsync(
            path,
            async rows =>
            {
                var count = 0;
                var importable = new List<StuckRow>();
                var others = new List<StuckRow>();
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    if (StuckRow.In(row) is not { } stuck)
                    {
                        continue;
                    }

                    count++;
                    var kept = stuck.MayImport ? importable : others;
                    if (kept.Count < keep)
                    {
                        kept.Add(stuck);
                    }
                }

                return new StuckRows(count, [.. importable.Concat(others).Take(keep)]);
            },
            ct);

    private Task<WhisparrAnswer<TRead>> QueueRowsAsync<TRead>(
        string path, Func<IAsyncEnumerable<JsonObject>, Task<TRead>> read, CancellationToken ct)
        => RowsAsync(
            path,
            (answer, token) => ListedRows.In(answer, "records", token),
            read,
            RequestLost(Queue),
            WhisparrTransport.RequestTimeout,
            ct);
}
