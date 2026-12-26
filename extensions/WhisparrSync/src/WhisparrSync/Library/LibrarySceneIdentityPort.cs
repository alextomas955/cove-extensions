using System.Runtime.CompilerServices;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;

namespace WhisparrSync.Library;

/// <summary>The identifiers the library's own scenes are known by, across the whole library.</summary>
/// <remarks>
/// Streamed, never answered as a collection: libraries reach millions of files, so a materialized
/// answer would grow with the library.
/// <para>
/// A video carrying a link only in the other source's namespace is not an identified scene here and
/// is not answered.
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
// retrying strategy, so a streamed read here still holds its projected rows until it ends.
// The host's endpoint rule is applied in memory. Comparing the two spellings as strings would answer
// that a video the host treats as identified carries no identity.
internal sealed class LibrarySceneIdentityPort(DbContext db, OptionsStore options)
{
    /// <summary>
    /// The identifier every identified scene in the library carries in
    /// <paramref name="source"/>'s namespace.
    /// </summary>
    /// <remarks>
    /// Every match is answered rather than one per video: several identifiers under one video are
    /// two spellings of one source, and the instance answers the second offer as a scene it holds.
    /// </remarks>
    public async IAsyncEnumerable<string> SceneIdentities(
        MetadataSource source, [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = await IdentityEndpoint.NamespacedAsync(options, source, ct).ConfigureAwait(false);

        var carried = db.Set<VideoRemoteId>()
            .AsNoTracking()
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
        ArgumentException.ThrowIfNullOrWhiteSpace(coveFolder);

        var namespaced = await IdentityEndpoint.NamespacedAsync(options, source, ct).ConfigureAwait(false);

        var carried = db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.ParentFolder!.Path == coveFolder)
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
                yield return new LibraryFileIdentity(NameOf(row.Path), row.RemoteId);
            }
        }
    }

    /// <summary>
    /// Every file the scene <paramref name="remoteId"/> names holds under
    /// <paramref name="coveRoot"/>, in path order.
    /// </summary>
    /// <remarks>
    /// One row per file of that one scene, streamed, so nothing here grows with the library. A
    /// scene the library holds several files for answers all of them: they are one scene's files
    /// and belong in one folder.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="remoteId"/> or <paramref name="coveRoot"/> is blank.
    /// </exception>
    public IAsyncEnumerable<string> SceneFilePathsUnder(
        string remoteId, MetadataSource source, string coveRoot, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(remoteId);
        ArgumentException.ThrowIfNullOrWhiteSpace(coveRoot);

        return SceneFilesAsync(remoteId, source, coveRoot, ct);
    }

    private async IAsyncEnumerable<string> SceneFilesAsync(
        string remoteId,
        MetadataSource source,
        string coveRoot,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = await IdentityEndpoint.NamespacedAsync(options, source, ct).ConfigureAwait(false);
        var prefix = PathCandidateGuard.PrefixOf(coveRoot);

        var carried = db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.Path.StartsWith(prefix))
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

    // The last segment, over the stored forward-slash spelling.
    private static string NameOf(string path)
    {
        var normalized = PathCandidateGuard.Normalize(path);
        var cut = normalized.LastIndexOf('/');
        return cut < 0 ? normalized : normalized[(cut + 1)..];
    }

    /// <summary>
    /// The same identifiers, each carried under one folder the library holds its files in, with
    /// every folder the library holds appearing whether or not an identifier was placed under it.
    /// </summary>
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
    /// A folder renamed or emptied while the walk runs can be answered once more, after the others,
    /// with the identifiers the walk could not place in order.
    /// </para>
    /// <para>
    /// An identifier whose files sit in several folders is carried under the first of them in path
    /// order and under no other, and one the library holds no file for is carried under no folder
    /// at all, so the identifiers this member yields are the same set, and the same number, as
    /// <see cref="SceneIdentities"/> yields. The folders no identifier was carried under still
    /// arrive, because their files are attached by the entries their other folders registered.
    /// </para>
    /// <para>
    /// Path order decides which folder carries an identifier and the root order decides when that
    /// folder is reached, so a scene holding files under two roots can be reached
    /// at one of them before it has been registered under the other. Its file there attaches on the
    /// next run, once the entry exists.
    /// </para>
    /// <para>
    /// With <paramref name="within"/> given, only that studio's or performer's videos and the
    /// folders their files sit in are walked, and an identifier the library holds no file for is
    /// not answered. The narrowing is a subquery in the database, so it holds nothing per video.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="within"/> names a kind this product does not express.
    /// </exception>
    // Two ordered reads walked in step rather than one joined query: the identity half has to be
    // filtered by the same-source rule in memory, which a join would have to apply before it could
    // decide whether a folder carries an identifier at all.
    //
    // Each identifier is placed under the first folder its files sit in, so the set and the count
    // this yields are the identity stream's own. Both reads are narrowed to one root at a time and
    // ordered by path, so they meet in step.
    public IAsyncEnumerable<LibrarySceneInFolder> SceneIdentitiesByFolder(
        MetadataSource source,
        IReadOnlyList<string> rootOrder,
        MonitoredEntity? within,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rootOrder);
        return ByFolderAsync(source, rootOrder, within, ct);
    }

    private async IAsyncEnumerable<LibrarySceneInFolder> ByFolderAsync(
        MetadataSource source,
        IReadOnlyList<string> rootOrder,
        MonitoredEntity? within,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var namespaced = await IdentityEndpoint.NamespacedAsync(options, source, ct).ConfigureAwait(false);
        var videos = within is null ? null : EntityFolderPort.VideoIdsOf(db, within.Kind, within.CoveId);

        // Offered before any folder, so an identifier the library holds no file for is registered
        // whatever the walk reaches afterwards. It links nothing: there is no folder to link, so
        // a walk over one entity, which only links, skips it.
        if (videos is null)
        {
            await foreach (var row in Placed(null).WithCancellation(ct).ConfigureAwait(false))
            {
                if (row.Folder is null
                    && IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
                {
                    yield return new LibrarySceneInFolder(null, row.RemoteId);
                }
            }
        }

        // Library roots can nest, so a folder is walked only under the first root in the order
        // that holds it. Walked under each, its scenes would be offered once per root.
        for (var index = 0; index < rootOrder.Count; index++)
        {
            var under = rootOrder[index];
            var earlier = rootOrder.Take(index).ToArray();
            await foreach (var placed in WalkAsync(
                folder => PathCandidateGuard.IsAtOrBelow(folder, under)
                    && !earlier.Any(root => PathCandidateGuard.IsAtOrBelow(folder, root)),
                namespaced,
                videos,
                ct).ConfigureAwait(false))
            {
                yield return placed;
            }
        }

        await foreach (var placed in WalkAsync(
            folder => !rootOrder.Any(root => PathCandidateGuard.IsAtOrBelow(folder, root)),
            namespaced,
            videos,
            ct).ConfigureAwait(false))
        {
            yield return placed;
        }
    }

    // The folder read and the identifier read, both ordered by path and both narrowed by the same
    // condition here rather than in the query, so they stay in step and nothing outlives one folder.
    // The narrowing is applied here because the aggregate that places an identifier cannot be
    // filtered afterwards: one of the two providers refuses to translate that at all. The order is the
    // database's collation, so the walk only tests two paths for equality: an order compared here can
    // disagree with the one the rows arrived in.
    private async IAsyncEnumerable<LibrarySceneInFolder> WalkAsync(
        Func<string, bool> includes,
        string namespaced,
        IQueryable<int>? videos,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await using var identities = Placed(videos).GetAsyncEnumerator(ct);
        var held = await MoveToAPlacedRowAsync(identities, includes).ConfigureAwait(false);

        await foreach (var folder in FolderPaths(videos).AsAsyncEnumerable()
            .WithCancellation(ct).ConfigureAwait(false))
        {
            if (!includes(folder))
            {
                continue;
            }

            var carriedHere = false;

            while (held
                && string.Equals(identities.Current.Folder, folder, StringComparison.Ordinal))
            {
                var row = identities.Current;
                if (IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
                {
                    carriedHere = true;
                    yield return new LibrarySceneInFolder(folder, row.RemoteId);
                }

                held = await MoveToAPlacedRowAsync(identities, includes).ConfigureAwait(false);
            }

            if (!carriedHere)
            {
                yield return new LibrarySceneInFolder(folder, null);
            }
        }

        // The two reads are separate statements, so a folder renamed or emptied between them is in the
        // first and not in the second. Its row matches no folder and holds back every row after it.
        while (held)
        {
            var row = identities.Current;
            if (IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            {
                yield return new LibrarySceneInFolder(row.Folder, row.RemoteId);
            }

            held = await MoveToAPlacedRowAsync(identities, includes).ConfigureAwait(false);
        }
    }

    // Skips rows this walk is not about, so the reader only ever sees rows whose folder the folder
    // read will also reach.
    private static async ValueTask<bool> MoveToAPlacedRowAsync(
        IAsyncEnumerator<PlacedIdentity> identities, Func<string, bool> includes)
    {
        while (await identities.MoveNextAsync().ConfigureAwait(false))
        {
            if (identities.Current.Folder is { } folder && includes(folder))
            {
                return true;
            }
        }

        return false;
    }

    // Joined rather than selected per row: the correlated form translates to SQL APPLY, which one of
    // the two providers this runs on refuses outright. Left, so an identifier the library holds no
    // file for keeps its place and is still offered; the aggregate passes over the empty side, so an
    // identifier held on two videos, one of them without files, still takes the folder of the one
    // that has them. Narrowed to one entity's videos where a query of them is given, which stays a
    // subquery in the database rather than a list held here.
    //
    // The folder is joined by its key rather than reached through the file's navigation. Through the
    // navigation the aggregate becomes a subquery correlated on each identifier, which scans the
    // identity table once per identifier: the host indexes it by video only. That grows with the
    // square of the library and outlives the host's command timeout well before a large one.
    private IAsyncEnumerable<PlacedIdentity> Placed(IQueryable<int>? videos)
        => IdentitiesOf(videos)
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
            })
            .OrderBy(row => row.Folder)
            .ThenBy(row => row.Endpoint)
            .ThenBy(row => row.RemoteId)
            .AsAsyncEnumerable()
            .Select(row => new PlacedIdentity(row.Endpoint, row.RemoteId, row.Folder));

    private IQueryable<string> FolderPaths(IQueryable<int>? videos)
        => FilesOf(videos)
            .Where(file => !string.IsNullOrWhiteSpace(file.ParentFolder!.Path))
            .Select(file => file.ParentFolder!.Path)
            .Distinct()
            .OrderBy(path => path);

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
    /// How many of the library's scenes carry no identity row in <paramref name="source"/>'s
    /// namespace.
    /// </summary>
    /// <remarks>One number whatever the library holds; what it counts is walked, never collected.</remarks>
    // Derived as the library's scene count minus the videos an identity row names. The same-source
    // rule cannot be expressed as a query, so it picks the stored endpoint spellings first. Those are
    // a handful however large the library is, and the database counts the videos carrying one.
    public async Task<int> CountUnidentifiedAsync(
        MetadataSource source, CancellationToken ct)
    {
        var namespaced = await IdentityEndpoint.NamespacedAsync(options, source, ct).ConfigureAwait(false);
        var scenes = await db.Set<Video>().AsNoTracking().CountAsync(ct).ConfigureAwait(false);

        var rows = db.Set<VideoRemoteId>().AsNoTracking();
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

        // Never below zero. The two reads are separate statements, so a video deleted between them
        // would otherwise make the skipped count read as a negative number on the page.
        return Math.Max(0, scenes - identified);
    }

    // One identifier the library carries, and the folder it was placed under. A null folder means
    // the library holds no file for it.
    private sealed record PlacedIdentity(string Endpoint, string? RemoteId, string? Folder);
}
