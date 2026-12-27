using System.Runtime.CompilerServices;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Identity;
using WhisparrSync.Paths;

namespace WhisparrSync.Library;

/// <summary>One file in a library folder, named, and the identifier its video carries.</summary>
internal sealed record LibraryFileIdentity(string FileName, string RemoteId);

/// <summary>One identifier the library holds, and the folder it is registered from.</summary>
/// <remarks>
/// A null <c>Folder</c> means the library holds no file for that identifier, so it is registered
/// and no folder is linked for it.
/// </remarks>
internal sealed record LibrarySceneInFolder(string? Folder, string RemoteId);

/// <summary>How many of some videos carry no identifier from one source, out of how many.</summary>
internal sealed record VideosWithoutSourceId(int Count, int Total);

/// <summary>The identifiers the library's own scenes are known by, across the whole library.</summary>
/// <remarks>
/// Streamed, never answered as a collection: libraries reach millions of files, so a materialized
/// answer would grow with the library.
/// <para>
/// A video carrying a link only in the other source's namespace is not an identified scene here and
/// is not answered.
/// </para>
/// <para>
/// Every member that takes a studio or a performer reads that entity's videos alone, through a subquery
/// in the database that holds nothing per video. Null reads the whole library.
/// </para>
/// <para>
/// A caller needing the number of identifiers enumerates <see cref="SceneIdentities"/> and counts
/// what it yields, never a count query of its own. The host's same-source rule is applied after the
/// query's own <c>Distinct</c>, and two spellings of one source occur in real data, so a count taken
/// in the database answers a different number from the stream a run walks.
/// </para>
/// </remarks>
// Binds the base DbContext: this extension compiles against the host's entity assembly but not
// against the assembly its context lives in, and the host registers the context as the base type.
// The de-duplication and the ordering are the database's and nothing here collects. A set assembled
// in memory would cost one loaded row per identified scene, so it would grow with the library.
// The host's context retries failed commands, and EF Core buffers a query's whole result under a
// retrying strategy, so a streamed read here still holds its projected rows until it ends. Reading the
// identifiers in pages would sort every one of them again for each page, because the host indexes them by
// video alone.
// The host's endpoint rule is applied in memory. Comparing the two spellings as strings would answer
// that a video the host treats as identified carries no identity.
internal sealed class LibrarySceneIdentityPort(DbContext db)
{
    /// <summary>
    /// The identifier every identified scene carries in <paramref name="source"/>'s namespace.
    /// </summary>
    /// <remarks>
    /// Every match is answered rather than one per video: several identifiers under one video are
    /// two spellings of one source, and the instance answers the second offer as a scene it holds.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="within"/> names a kind this product does not express.
    /// </exception>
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

    /// <summary>
    /// The identifier each file directly in <paramref name="coveFolder"/> carries, by file name.
    /// </summary>
    /// <remarks>
    /// One row per identified file in that one folder, so nothing here grows with the library. The
    /// name rather than the whole path, because a caller pairs these against a listing the instance
    /// answered for the same folder under its own spelling of it.
    /// </remarks>
    public async IAsyncEnumerable<LibraryFileIdentity> FileIdentitiesIn(
        string coveFolder,
        MetadataSource source,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);

        var carried = db.Set<VideoFile>()
            .AsNoTracking()
            .Join(
                db.Set<Folder>().Where(folder => folder.Path == coveFolder),
                file => file.ParentFolderId,
                folder => folder.Id,
                (file, _) => file)
            .Join(
                db.Set<VideoRemoteId>().AsNoTracking(),
                file => file.VideoId,
                row => row.VideoId,
                (file, row) => new { file.Path, row.Endpoint, row.RemoteId })
            .Distinct()
            .AsAsyncEnumerable();

        await foreach (var row in carried.WithCancellation(ct).ConfigureAwait(false))
        {
            if (IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            {
                yield return new LibraryFileIdentity(PathText.LeafOf(row.Path), row.RemoteId);
            }
        }
    }

    /// <summary>
    /// Every file the scene <paramref name="remoteId"/> names holds under
    /// <paramref name="coveRoot"/>, one of <paramref name="coveRoots"/>, in path order.
    /// </summary>
    /// <remarks>
    /// One row per file of that one scene, streamed, so nothing here grows with the library. A
    /// scene the library holds several files for answers all of them: they are one scene's files
    /// and belong in one folder.
    /// </remarks>
    public async IAsyncEnumerable<string> SceneFilePathsUnder(
        string remoteId,
        MetadataSource source,
        string coveRoot,
        IReadOnlyList<string> coveRoots,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);

        var carried = db.Set<VideoFile>()
            .AsNoTracking()
            .Where(StoredPath.IsUnder(coveRoot, coveRoots))
            .Join(
                db.Set<VideoRemoteId>().AsNoTracking().Where(row => row.RemoteId == remoteId),
                file => file.VideoId,
                row => row.VideoId,
                (file, row) => new { file.Path, row.Endpoint })
            .Distinct()
            .OrderBy(row => row.Path)
            .AsAsyncEnumerable();

        await foreach (var row in carried.WithCancellation(ct).ConfigureAwait(false))
        {
            // The host's same-source rule cannot be expressed as a query, so a row carrying the
            // identifier under another source's namespace is dropped here rather than joined out.
            if (EndpointMatchGuard.SameSource(row.Endpoint, namespaced))
            {
                yield return row.Path;
            }
        }
    }

    /// <summary>The same identifiers, each carried under one folder the library holds its files in.</summary>
    /// <remarks>
    /// The root order is the library roots in the order their folders are to be walked, and a folder
    /// under none of them is walked after all of them. A folder under several nested roots is walked
    /// once, under the first of them in that order.
    /// <para>
    /// Ordered by that and then by folder, so a caller walking this stream
    /// reaches a folder's identifiers together and knows the folder is finished when the next one
    /// arrives. A caller that puts the roots its instance can reach first therefore reaches
    /// something it can act on early. Streamed one row at a time for the reason
    /// <see cref="SceneIdentities"/> is.
    /// </para>
    /// <para>
    /// An identifier whose files sit in several folders is carried under the first of them in path
    /// order and under no other, and one the library holds no file for is carried under no folder
    /// at all, so the identifiers this member yields are the same set, and the same number, as
    /// <see cref="SceneIdentities"/> yields.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="within"/> names a kind this product does not express.
    /// </exception>
    // One query, whatever the number of roots.
    public async IAsyncEnumerable<LibrarySceneInFolder> SceneIdentitiesByFolder(
        MetadataSource source,
        IReadOnlyList<string> rootOrder,
        MonitoredEntity? within,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var videos = VideosOf(within);

        // Joined rather than selected per row: the correlated form translates to SQL APPLY, which one of
        // the two providers this runs on refuses outright. Left, so an identifier the library holds no
        // file for keeps its place; the aggregate passes over the empty side, so an identifier held on
        // two videos, one of them without files, still takes the folder of the one that has them.
        //
        // The folder is joined by its key rather than reached through the file's navigation. Through the
        // navigation the aggregate becomes a subquery correlated on each identifier, which scans the
        // identity table once per identifier: the host indexes it by video only. That grows with the
        // square of the library and outlives the host's command timeout well before a large one.
        var placed = IdentitiesOf(videos)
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
                    Folder = file == null ? null : file.Path,
                })
            .GroupBy(row => new { row.Endpoint, row.RemoteId })
            .Select(group => new
            {
                group.Key.Endpoint,
                group.Key.RemoteId,
                Folder = group.Min(row => row.Folder),
            });

        // The identifiers with no folder first, then the folders by the first root in the order that
        // holds them, then by path. Sorting by one root after another does that, because a root inside an
        // earlier one holds no folder that the earlier one does not, and is left out. The order of the
        // paths is the database's collation, so a reader only tests two of them for equality.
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
                yield return new LibrarySceneInFolder(row.Folder, row.RemoteId);
            }
        }
    }

    // A null answer is every video the library holds.
    private IQueryable<int>? VideosOf(MonitoredEntity? within)
        => within is null ? null : EntityFiles.VideoIdsOf(db, within.Kind, within.CoveId);

    private IQueryable<VideoRemoteId> IdentitiesOf(IQueryable<int>? videos)
    {
        var rows = db.Set<VideoRemoteId>().AsNoTracking();
        return videos is null ? rows : rows.Where(row => videos.Any(id => id == row.VideoId));
    }

    private IQueryable<VideoFile> FilesOf(IQueryable<int>? videos)
    {
        var files = db.Set<VideoFile>().AsNoTracking();
        return videos is null ? files : files.Where(file => videos.Any(id => id == file.VideoId));
    }

    /// <summary>
    /// How many videos carry no identifier in <paramref name="source"/>'s namespace, so none of them can
    /// be matched to a scene.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="within"/> names a kind this product does not express.
    /// </exception>
    // Derived as the number of videos minus the ones an identity row names. The same-source rule cannot
    // be expressed as a query, so it picks the stored endpoint spellings first. Those are a handful
    // however large the library is, and the database counts the videos carrying one.
    public async Task<VideosWithoutSourceId> CountWithoutSourceIdAsync(
        MetadataSource source, MonitoredEntity? within, CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var videos = VideosOf(within);
        var total = await (videos ?? db.Set<Video>().Select(video => video.Id))
            .CountAsync(ct).ConfigureAwait(false);

        var rows = IdentitiesOf(videos);
        var stored = await rows.Select(row => row.Endpoint).Distinct().ToListAsync(ct).ConfigureAwait(false);
        var spellings = stored
            .Where(endpoint => EndpointMatchGuard.SameSource(endpoint, namespaced))
            .ToList();

        var identified = await rows
            .Where(row => spellings.Contains(row.Endpoint) && !string.IsNullOrWhiteSpace(row.RemoteId))
            .Select(row => row.VideoId)
            .Distinct()
            .CountAsync(ct)
            .ConfigureAwait(false);

        // Never below zero. The two reads are separate statements, so a video added between them would
        // otherwise make the count read as a negative number on the page.
        return new VideosWithoutSourceId(Math.Max(0, total - identified), total);
    }
}
