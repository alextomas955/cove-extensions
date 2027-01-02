using System.Runtime.CompilerServices;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Paths;

namespace WhisparrSync.Library;

/// <summary>
/// A null <c>Folder</c> means the library holds no file for that identifier, so it is registered
/// and no folder is linked for it. <c>VideoId</c> is the first of the videos that have the identifier.
/// </summary>
internal sealed record LibrarySceneInFolder(string? Folder, string RemoteId, int VideoId);

/// <summary>A file of a scene, and the video that has it.</summary>
internal sealed record LibrarySceneFile(string Path, int VideoId);

internal sealed record VideosWithoutSourceId(int Count, int Total);

/// <summary>The identifiers of the library's scenes in one source, for the whole library or one
/// entity.</summary>
/// <remarks>
/// Cove's same-source rule cannot be translated into a query, so a count in the database needs the
/// stored spellings of the source first. <see cref="SpellingsAsync"/> reads them.
/// </remarks>
// Cove's context retries failed commands, and EF Core buffers a whole result under a retrying
// strategy, so AsAsyncEnumerable holds one short row for each scene. Reading in pages would sort
// them all again for each page, because Cove indexes identifiers by video alone.
internal sealed class LibrarySceneIdentityPort(DbContext db, DownloadedMoviePort movies)
{
    internal const int RowsInOneRead = 1000;

    /// <summary>
    /// Answers every match, because several identifiers under one video can be two spellings of one
    /// source. Whisparr answers the second as a scene it holds.
    /// </summary>
    public async IAsyncEnumerable<string> SceneIdentities(
        MetadataSource source, MonitoredEntity? within, [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);

        var carried = IdentitiesOf(VideosOf(within))
            .Select(row => new { row.Endpoint, row.RemoteId })
            .Distinct()
            .OrderBy(row => row.Endpoint)
            .ThenBy(row => row.RemoteId)
            .AsAsyncEnumerable();

        await foreach (var row in carried.WithCancellation(ct).ConfigureAwait(false))
        {
            if (IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            {
                yield return row.RemoteId;
            }
        }
    }

    /// <summary>Every file of the scene, the newest first.</summary>
    public async Task<IReadOnlyList<LibrarySceneFile>> SceneFilesAsync(
        string remoteId, MetadataSource source, CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var carried = await db.Set<VideoFile>()
            .AsNoTracking()
            .Join(
                IdentitiesOf(videos: null).Where(row => row.RemoteId == remoteId),
                file => file.VideoId,
                row => row.VideoId,
                (file, row) => new { file.Id, file.Path, row.VideoId, row.Endpoint })
            .OrderByDescending(row => row.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Cove's same-source rule cannot be translated into a query, so it is applied in memory. A video can
        // have the scene under two spellings of the source.
        return
        [
            .. carried
                .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, namespaced))
                .Select(row => new LibrarySceneFile(row.Path, row.VideoId))
                .Distinct(),
        ];
    }

    /// <summary>Whether a video with the identifier has a file, under any spelling of the source.</summary>
    public async Task<bool> HasFileAsync(string remoteId, MetadataSource source, CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var stored = await IdentitiesOf(videos: null)
            .Where(row => row.RemoteId == remoteId
                && db.Set<VideoFile>().Any(file => file.VideoId == row.VideoId))
            .Select(row => row.Endpoint)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return stored.Exists(endpoint => EndpointMatchGuard.SameSource(endpoint, namespaced));
    }

    /// <summary>The same identifiers as <see cref="SceneIdentities"/>, each with one folder that
    /// holds its files.</summary>
    /// <remarks>
    /// Folders come in the order of the library roots given, and a folder under none of them comes
    /// last. An identifier with files in several folders comes once, under the first in path order,
    /// and one with no file comes with no folder.
    /// </remarks>
    /// <param name="source">The source of the identifiers.</param>
    /// <param name="rootOrder">The library roots.</param>
    /// <param name="within">Null for the whole library.</param>
    /// <param name="ct">Stops the read.</param>
    /// <param name="besides">Entities of the same kind whose identifiers are left out.</param>
    /// <param name="onlyWithAFile">Leaves out only those that one of them has a file for.</param>
    public async IAsyncEnumerable<LibrarySceneInFolder> SceneIdentitiesByFolder(
        MetadataSource source,
        IReadOnlyList<string> rootOrder,
        MonitoredEntity? within,
        [EnumeratorCancellation] CancellationToken ct,
        int[]? besides = null,
        bool onlyWithAFile = false)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var videos = VideosOf(within);

        // Joined, because the correlated form translates to SQL APPLY, which one of the two
        // providers this runs on refuses. A left join keeps an identifier that has no file.
        //
        // The folder is joined by its key. Reached through the file's navigation, the aggregate
        // becomes a subquery that scans the identity table once for each identifier, which outlives
        // Cove's command timeout on a large library.
        var placed = (within is null
                ? IdentitiesOf(videos)
                : Without(IdentitiesOf(videos), within.Kind, besides, onlyWithAFile))
            .GroupJoin(
                FilesOf(videos)
                    .Join(
                        db.Set<Folder>().AsNoTracking(),
                        file => file.ParentFolderId,
                        folder => folder.Id,
                        (file, folder) => new { file.VideoId, folder.Path })
                    .Where(file => !string.IsNullOrWhiteSpace(file.Path)),
                row => row.VideoId,
                file => file.VideoId,
                (row, matched) => new { row, matched })
            .SelectMany(
                joined => joined.matched.DefaultIfEmpty(),
                (joined, file) => new
                {
                    joined.row.Endpoint,
                    joined.row.RemoteId,
                    joined.row.VideoId,
                    Folder = file == null ? null : file.Path,
                })
            .GroupBy(row => new { row.Endpoint, row.RemoteId })
            .Select(group => new
            {
                group.Key.Endpoint,
                group.Key.RemoteId,
                Folder = group.Min(row => row.Folder),
                VideoId = group.Min(row => row.VideoId),
            });

        // Identifiers with no folder first, then by root, then by path. A root inside an earlier
        // one is left out, because the earlier one already sorted its folders.
        var ordered = placed.OrderBy(row => row.Folder != null);
        foreach (var root in rootOrder.Where((root, at) =>
            !rootOrder.Take(at).Any(earlier => PathText.IsAtOrBelow(root, earlier))))
        {
            var prefix = PathText.PrefixOf(root);
            ordered = ordered.ThenBy(
                row => !StoredPath.Upper(row.Folder + PathText.Separator).StartsWith(StoredPath.Upper(prefix)));
        }

        await foreach (var row in ordered
            .ThenBy(row => row.Folder)
            .ThenBy(row => row.Endpoint)
            .ThenBy(row => row.RemoteId)
            .AsAsyncEnumerable().WithCancellation(ct).ConfigureAwait(false))
        {
            if (IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            {
                yield return new LibrarySceneInFolder(row.Folder, row.RemoteId, row.VideoId);
            }
        }
    }

    /// <summary>
    /// The scene identifiers and the movie keys of the videos in the folders that are not on disk, also those that
    /// Whisparr got the files for and that the videos no longer have. A drive that is away is why, or a folder that
    /// was deleted outside Cove.
    /// </summary>
    public async IAsyncEnumerable<string> StoredInMissingFolders(
        MetadataSource source, [EnumeratorCancellation] CancellationToken ct)
    {
        var folders = db.Set<Folder>().AsNoTracking()
            .Where(folder => db.Set<VideoFile>().Any(file => file.ParentFolderId == folder.Id))
            .OrderBy(folder => folder.Id)
            .Select(folder => new { folder.Id, folder.Path });
        var page = await folders.Take(RowsInOneRead).ToListAsync(ct).ConfigureAwait(false);
        while (page.Count > 0)
        {
            foreach (var folder in page.Where(folder => !Directory.Exists(folder.Path)))
            {
                await foreach (var stored in StoredInFolder(folder.Id, source, ct).ConfigureAwait(false))
                {
                    yield return stored;
                }
            }

            var last = page[^1].Id;
            page = await folders.Where(folder => folder.Id > last).Take(RowsInOneRead).ToListAsync(ct)
                .ConfigureAwait(false);
        }
    }

    // One folder can hold the whole library.
    private async IAsyncEnumerable<string> StoredInFolder(
        int folderId, MetadataSource source, [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var videos = db.Set<VideoFile>()
            .Where(file => file.ParentFolderId == folderId && file.VideoId != null)
            .Select(file => file.VideoId!.Value);
        var page = await PageAfterAsync(0).ConfigureAwait(false);
        while (page.Count > 0)
        {
            var (first, last) = (page[0], page[^1]);
            var some = videos.Where(id => id >= first && id <= last);
            var current = await IdentitiesOf(some).Select(row => new { row.Endpoint, row.RemoteId })
                .ToListAsync(ct).ConfigureAwait(false);
            var noted = await db.Set<DownloadedFileEntity>()
                .Where(row => some.Any(video => video == row.VideoId))
                .Select(row => row.RemoteId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false);
            foreach (var stored in current
                .Where(row => IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
                .Select(row => row.RemoteId)
                .Union(noted))
            {
                yield return stored;
            }

            page = await PageAfterAsync(last).ConfigureAwait(false);
        }

        Task<List<int>> PageAfterAsync(int last)
            => videos.Where(id => id > last).Distinct().OrderBy(id => id).Take(RowsInOneRead).ToListAsync(ct);
    }

    // Null is every video in the library.
    private IQueryable<int>? VideosOf(MonitoredEntity? within)
        => within is null ? null : EntityFiles.VideoIdsOf(db, within.Kind, within.CoveId);

    private IQueryable<int> VideosOf(WhisparrEntityKind kind, int[] coveIds)
        => EntityFiles.VideosOf(db, kind)
            .Where(video => coveIds.Contains(video.EntityId))
            .Select(video => video.VideoId)
            .Distinct();

    private IQueryable<VideoRemoteId> IdentitiesOf(IQueryable<int>? videos)
        => videos is null
            ? movies.SceneIdentities
            : movies.SceneIdentities.Where(row => videos.Any(id => id == row.VideoId));

    private IQueryable<VideoRemoteId> Without(
        IQueryable<VideoRemoteId> identities, WhisparrEntityKind kind, int[]? coveIds, bool onlyWithAFile = false)
    {
        if (coveIds is not { Length: > 0 })
        {
            return identities;
        }

        var others = IdentitiesOf(VideosOf(kind, coveIds));
        if (onlyWithAFile)
        {
            others = others.Where(row => db.Set<VideoFile>().Any(file => file.VideoId == row.VideoId));
        }

        return identities.Where(
            row => !others.Any(other => other.Endpoint == row.Endpoint && other.RemoteId == row.RemoteId));
    }

    private IQueryable<VideoFile> FilesOf(IQueryable<int>? videos)
    {
        var files = db.Set<VideoFile>().AsNoTracking();
        return videos is null ? files : files.Where(file => videos.Any(id => id == file.VideoId));
    }

    /// <summary>
    /// How many identifiers the entities have together, less those that <paramref name="besides"/> have.
    /// One that several of them share counts once.
    /// </summary>
    public async Task<int> CountScenesAsync(
        MetadataSource source, WhisparrEntityKind kind, int[] coveIds, int[] besides, CancellationToken ct)
    {
        var rows = Without(IdentitiesOf(VideosOf(kind, coveIds)), kind, besides);
        var spellings = await SpellingsAsync(source, rows, ct).ConfigureAwait(false);
        return await rows
            .Where(row => spellings.Contains(row.Endpoint) && !string.IsNullOrWhiteSpace(row.RemoteId))
            .Select(row => new { row.Endpoint, row.RemoteId })
            .Distinct()
            .CountAsync(ct)
            .ConfigureAwait(false);
    }

    public Task<VideosWithoutSourceId> CountWithoutSourceIdAsync(
        MetadataSource source, MonitoredEntity? within, CancellationToken ct)
        => CountWithoutSourceIdAsync(source, VideosOf(within), ct);

    /// <summary>The same for several entities together. A video of more than one of them counts once.</summary>
    public Task<VideosWithoutSourceId> CountWithoutSourceIdAsync(
        MetadataSource source, WhisparrEntityKind kind, int[] coveIds, CancellationToken ct)
        => CountWithoutSourceIdAsync(source, VideosOf(kind, coveIds), ct);

    // There are only a few spellings, however large the library is.
    private static async Task<string[]> SpellingsAsync(
        MetadataSource source, IQueryable<VideoRemoteId> rows, CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var stored = await rows.Select(row => row.Endpoint).Distinct().ToListAsync(ct).ConfigureAwait(false);
        return [.. stored.Where(endpoint => EndpointMatchGuard.SameSource(endpoint, namespaced))];
    }

    // Counted as all videos less the ones an identity row names. A movie needs no such identifier, so
    // it is not counted at all.
    private async Task<VideosWithoutSourceId> CountWithoutSourceIdAsync(
        MetadataSource source, IQueryable<int>? videos, CancellationToken ct)
    {
        var total = await (videos ?? db.Set<Video>().Select(video => video.Id))
            .Where(id => !movies.VideoIds.Any(movie => movie == id))
            .CountAsync(ct).ConfigureAwait(false);

        var rows = IdentitiesOf(videos);
        var spellings = await SpellingsAsync(source, rows, ct).ConfigureAwait(false);

        var identified = await rows
            .Where(row => spellings.Contains(row.Endpoint) && !string.IsNullOrWhiteSpace(row.RemoteId))
            .Select(row => row.VideoId)
            .Distinct()
            .CountAsync(ct)
            .ConfigureAwait(false);

        // The two reads are separate statements, so a video can be added between them.
        return new VideosWithoutSourceId(Math.Max(0, total - identified), total);
    }
}
