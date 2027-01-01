using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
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

    /// <summary>
    /// Has Whisparr block the release for what it was downloaded for, and take the download off its queue.
    /// Whisparr then searches for another release, unless the user turned that off there.
    /// </summary>
    /// <param name="queueId">Whisparr's own id of the row. The caller answers for what it names.</param>
    /// <param name="deleteFiles">
    /// True has the download client delete the download with its files first. Where the client does not
    /// answer, Whisparr changes nothing. False leaves the download in the client, which goes on seeding it.
    /// </param>
    public async Task<WhisparrAnswer> RejectDownloadAsync(int queueId, bool deleteFiles, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.QueueApi api) => api.DeleteQueueByIdAsync(
                queueId,
                removeFromClient: deleteFiles,
                blocklist: true,
                skipRedownload: false,
                cancellationToken: ct),
            ct,
            about: Queue).ConfigureAwait(false);

    /// <summary>What Whisparr does next where the user rejects the download.</summary>
    /// <remarks>
    /// The queue does not answer this. It names the scene that the file name fits, and its row can keep an old
    /// monitored state. Whisparr blocks the release for the scene that it downloaded it for.
    /// </remarks>
    public async Task<StuckAfterReject> ReadAfterRejectAsync(string downloadId, CancellationToken ct)
    {
        if ((await ReadNewestGrabAsync(downloadId, ct).ConfigureAwait(false)).Value is not [var grab])
        {
            return StuckAfterReject.Unknown;
        }

        var entry = await GeneratedReadAsync(
            (WhisparrApi.MovieApi api) => api.GetMovieByIdAsync(
                grab.HeldId.ToString(CultureInfo.InvariantCulture), ct),
            ct).ConfigureAwait(false);
        var settings = await GeneratedReadAsync(
            (WhisparrApi.DownloadClientConfigApi api) => api.GetConfigDownloadclientAsync(ct), ct, about: Settings)
            .ConfigureAwait(false);
        var indexers = await ReadIndexersAsync(ct).ConfigureAwait(false);
        return AfterRejectProjector.Of(entry.Value, settings.Value, indexers.Value, grab.IsPicked);
    }

    /// <summary>
    /// The last release that Whisparr downloaded under this id, which is the one that it blocks on a reject.
    /// Empty where it has no record of one.
    /// </summary>
    public async Task<WhisparrAnswer<IReadOnlyList<GrabbedRelease>>> ReadNewestGrabAsync(
        string downloadId, CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.HistoryApi api) => api.GetHistoryAsync(
                    page: 1,
                    pageSize: 1,
                    sortKey: NewestFirstSortKey,
                    sortDirection: Whisparr5.Net.Model.SortDirection.Descending,
                    eventType: new List<int> { HistoryProjector.GrabbedEventNumber },
                    downloadId: downloadId,
                    cancellationToken: ct),
                ct,
                about: "the history of a download").ConfigureAwait(false))
            .Read(HistoryProjector.GrabsIn);

    /// <summary>
    /// Whether the last thing Whisparr did with the download was to import it. An older import does not
    /// count, because Whisparr can download the same release again.
    /// </summary>
    /// <remarks>Its queue goes on listing a download for some seconds after the import.</remarks>
    public async Task<WhisparrAnswer<bool?>> ReadWasImportedAsync(string downloadId, CancellationToken ct)
        => (await GeneratedReadAsync(
                (WhisparrApi.HistoryApi api) => api.GetHistoryAsync(
                    page: 1,
                    pageSize: 1,
                    sortKey: NewestFirstSortKey,
                    sortDirection: Whisparr5.Net.Model.SortDirection.Descending,
                    downloadId: downloadId,
                    cancellationToken: ct),
                ct,
                about: "the history of a download").ConfigureAwait(false))
            .Read(HistoryProjector.NewestIsAnImportIn);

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
