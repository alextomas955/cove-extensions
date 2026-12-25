using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;

namespace WhisparrSync.Library;

/// <summary>One card's Cove id beside the identifier the connected instance is given for it.</summary>
public readonly record struct LibraryCardIdentity(int CoveId, string RemoteId);

/// <summary>One file Cove added, the video it belongs to, and when Cove added it.</summary>
/// <remarks>A null <c>VideoId</c> is a file that belongs to no video.</remarks>
public readonly record struct AddedVideoFile(int FileId, int? VideoId, DateTimeOffset AddedAtUtc);

/// <summary>Where one library file is: its folder and its full path.</summary>
public readonly record struct LibraryFilePlace(string Folder, string Path);

/// <summary>One of Cove's video identifier rows, and the video it names.</summary>
public readonly record struct IdentifierRow(int RowId, int VideoId);

/// <summary>What one scene is known by on the connected instance, or why it is known by nothing.</summary>
/// <remarks>
/// A scene the library names no identifier for and a scene it names several different ones for are
/// held apart, because they send a reader to different places: one link is missing, the other is a
/// link on the scene's own page that does not belong there.
/// </remarks>
public readonly record struct SceneCardIdentity(string? RemoteId, SceneRefusalKind Refusal)
{
    /// <summary>The library names no identifier for the scene in the namespace asked about.</summary>
    public static SceneCardIdentity Unmatched { get; } =
        new(null, SceneRefusalKind.NoIdentityInThisNamespace);

    /// <summary>
    /// The library names several different identifiers for the scene in that namespace.
    /// </summary>
    /// <remarks>
    /// Answered instead of one of them, because which scene an outbound request would name would
    /// depend on which row was read first.
    /// </remarks>
    public static SceneCardIdentity Ambiguous { get; } =
        new(null, SceneRefusalKind.SeveralIdentitiesInThisNamespace);

    /// <summary>The scene is named by <paramref name="remoteId"/>.</summary>
    public static SceneCardIdentity At(string remoteId)
        => new(remoteId, SceneRefusalKind.None);
}

/// <summary>Which identifier each scene card on one page is known by.</summary>
public interface ILibraryCardIdentityPort
{
    /// <summary>
    /// The identifier each of <paramref name="coveIds"/> is known by, for the ones that have exactly
    /// one, in the order they were given.
    /// </summary>
    /// <remarks>
    /// A video the library names no single identifier for is absent from the answer rather than
    /// carried with a blank, so a caller has nothing to send for it.
    /// </remarks>
    Task<IReadOnlyList<LibraryCardIdentity>> ResolveAsync(
        IReadOnlyList<int> coveIds, MetadataSource source, CancellationToken ct);

    /// <summary>
    /// What the one scene <paramref name="coveId"/> names is known by in
    /// <paramref name="source"/>'s namespace, or why it is known by nothing.
    /// </summary>
    /// <remarks>
    /// Answered for a caller acting on one scene, which owes the reader the reason. A page read
    /// takes <see cref="ResolveAsync"/> instead, where an unresolved card is simply absent.
    /// </remarks>
    Task<SceneCardIdentity> ResolveOneAsync(
        int coveId, MetadataSource source, CancellationToken ct);

    /// <summary>The title the library gives the scene <paramref name="coveId"/>, or null.</summary>
    /// <remarks>Null where the library holds no title for it, or no such scene.</remarks>
    Task<string?> TitleOfAsync(int coveId, CancellationToken ct);

    /// <summary>
    /// The folder the first of <paramref name="coveId"/>'s files sits in, in path order, or null
    /// where the library holds no file for it.
    /// </summary>
    Task<string?> FolderOfAsync(int coveId, CancellationToken ct);

    /// <summary>
    /// Where the file at the row <paramref name="fileId"/> is now, or null where that row is gone or is
    /// no longer a file of <paramref name="coveId"/>.
    /// </summary>
    Task<LibraryFilePlace?> PlaceOfFileAsync(int coveId, int fileId, CancellationToken ct);

    /// <summary>
    /// At most <paramref name="take"/> of the video files Cove added after <paramref name="after"/>,
    /// oldest first, and by file id among files added at the same instant.
    /// </summary>
    /// <remarks>
    /// One page, so what it materializes is bounded by <paramref name="take"/> whatever the library
    /// holds. A caller reads the next page after the last answered file, which answers each file
    /// once even where files added at one instant straddle two pages.
    /// </remarks>
    Task<IReadOnlyList<AddedVideoFile>> FilesAddedAfterAsync(
        LinkAfterScanMark after, int take, CancellationToken ct);

    /// <summary>The last of Cove's video identifier rows, 0 where it holds none.</summary>
    Task<int> LastIdentifierRowAsync(CancellationToken ct);

    /// <summary>
    /// At most <paramref name="take"/> of the video identifier rows after <paramref name="mark"/>'s
    /// row and up to <paramref name="throughRow"/>, of any metadata source, whose video holds a file
    /// Cove added after the setting was turned on. In the order Cove numbered them.
    /// </summary>
    /// <remarks>
    /// One page, bounded by <paramref name="take"/>. Empty where the mark holds no row yet.
    /// </remarks>
    Task<IReadOnlyList<IdentifierRow>> IdentifierRowsAfterAsync(
        LinkAfterScanMark mark, int throughRow, int take, CancellationToken ct);

    /// <summary>
    /// Whether one of those rows after <paramref name="mark"/>'s row names the video
    /// <paramref name="coveId"/>.
    /// </summary>
    Task<bool> IdentifiedAfterAsync(LinkAfterScanMark mark, int coveId, CancellationToken ct);
}

// Binds the base DbContext: this extension compiles against the host's entity assembly but not
// against the assembly its context lives in, and the host registers the context as the base type.
// The query is filtered to the ids the caller asked about, so what it materializes is bounded by one
// rendered page whatever the library holds.
// The host's endpoint rule is applied in memory. Comparing the two spellings as strings would answer
// that a video the host treats as identified carries no identity.
// A video whose matching rows name different scenes is answered for by nothing, because which one an
// outbound request would name depends on row order.
internal sealed class LibraryCardIdentityPort(DbContext db, OptionsStore options)
    : ILibraryCardIdentityPort
{
    public async Task<IReadOnlyList<LibraryCardIdentity>> ResolveAsync(
        IReadOnlyList<int> coveIds, MetadataSource source, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(coveIds);

        var wanted = coveIds.Where(coveId => coveId >= 1).Distinct().ToArray();
        if (wanted.Length == 0)
        {
            return [];
        }

        var named = await NamedIn(wanted, source, ct).ConfigureAwait(false);
        var matched = named
            .Where(rows => rows.Value.Count == 1)
            .ToDictionary(rows => rows.Key, rows => rows.Value[0]);

        return [.. coveIds
            .Distinct()
            .Where(matched.ContainsKey)
            .Select(coveId => new LibraryCardIdentity(coveId, matched[coveId]))];
    }

    public async Task<SceneCardIdentity> ResolveOneAsync(
        int coveId, MetadataSource source, CancellationToken ct)
    {
        if (coveId < 1)
        {
            return SceneCardIdentity.Unmatched;
        }

        var named = await NamedIn([coveId], source, ct).ConfigureAwait(false);
        if (!named.TryGetValue(coveId, out var carried) || carried.Count == 0)
        {
            return SceneCardIdentity.Unmatched;
        }

        return carried.Count == 1
            ? SceneCardIdentity.At(carried[0])
            : SceneCardIdentity.Ambiguous;
    }

    public Task<string?> TitleOfAsync(int coveId, CancellationToken ct)
        => db.Set<Video>()
            .AsNoTracking()
            .Where(video => video.Id == coveId)
            .Select(video => video.Title)
            .FirstOrDefaultAsync(ct);

    public Task<string?> FolderOfAsync(int coveId, CancellationToken ct)
        => db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.VideoId == coveId)
            .OrderBy(file => file.Path)
            .Select(file => file.ParentFolder!.Path)
            .FirstOrDefaultAsync(ct);

    public Task<LibraryFilePlace?> PlaceOfFileAsync(int coveId, int fileId, CancellationToken ct)
        => db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.Id == fileId && file.VideoId == coveId)
            .Select(file => (LibraryFilePlace?)new LibraryFilePlace(file.ParentFolder!.Path, file.Path))
            .FirstOrDefaultAsync(ct);

    // Cove stamps the instant in UTC. A provider that reads it back with no kind gets it marked as
    // UTC rather than shifted by the server's local offset.
    public async Task<IReadOnlyList<AddedVideoFile>> FilesAddedAfterAsync(
        LinkAfterScanMark after, int take, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(after);

        var since = after.AddedAtUtc.UtcDateTime;
        var afterId = after.FileId;
        var added = await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.CreatedAt > since || (file.CreatedAt == since && file.Id > afterId))
            .OrderBy(file => file.CreatedAt)
            .ThenBy(file => file.Id)
            .Take(take)
            .Select(file => new { file.Id, file.VideoId, file.CreatedAt })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. added.Select(file => new AddedVideoFile(
            file.Id,
            file.VideoId,
            new DateTimeOffset(DateTime.SpecifyKind(file.CreatedAt, DateTimeKind.Utc))))];
    }

    public async Task<int> LastIdentifierRowAsync(CancellationToken ct)
        => await db.Set<VideoRemoteId>()
            .MaxAsync(row => (int?)row.Id, ct)
            .ConfigureAwait(false) ?? 0;

    public async Task<IReadOnlyList<IdentifierRow>> IdentifierRowsAfterAsync(
        LinkAfterScanMark mark, int throughRow, int take, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mark);

        return await IdentifiedAfter(mark)
            .Where(row => row.Id <= throughRow)
            .OrderBy(row => row.Id)
            .Take(take)
            .Select(row => new IdentifierRow(row.Id, row.VideoId))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    public Task<bool> IdentifiedAfterAsync(LinkAfterScanMark mark, int coveId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mark);

        return IdentifiedAfter(mark).AnyAsync(row => row.VideoId == coveId, ct);
    }

    private IQueryable<VideoRemoteId> IdentifiedAfter(LinkAfterScanMark mark)
    {
        var afterRow = mark.IdentifiedAfterRow;
        var since = mark.SinceUtc.UtcDateTime;
        var files = db.Set<VideoFile>();

        return db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => row.Id > afterRow
                && files.Any(file => file.VideoId == row.VideoId && file.CreatedAt > since));
    }

    // The distinct identifiers each video carries in the namespace, so a caller can tell a video
    // named by nothing from one named by several.
    private async Task<Dictionary<int, IReadOnlyList<string>>> NamedIn(
        IReadOnlyList<int> wanted, MetadataSource source, CancellationToken ct)
    {
        var namespaced = await IdentityEndpoint.NamespacedAsync(options, source, ct)
            .ConfigureAwait(false);

        var carried = await db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => wanted.Contains(row.VideoId))
            .Select(row => new { row.VideoId, row.Endpoint, row.RemoteId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return carried
            .Where(row => IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            .GroupBy(row => row.VideoId)
            .ToDictionary(
                rows => rows.Key,
                IReadOnlyList<string> (rows) =>
                    [.. rows.Select(row => row.RemoteId).Distinct(StringComparer.Ordinal)]);
    }
}
