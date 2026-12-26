using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Options;

namespace WhisparrSync.Linking;

/// <summary>One file Cove added, the video it belongs to, and when Cove added it.</summary>
/// <remarks>A null <c>VideoId</c> is a file that belongs to no video.</remarks>
internal readonly record struct AddedVideoFile(int FileId, int? VideoId, DateTimeOffset AddedAtUtc);

/// <summary>One of Cove's video identifier rows, and the video it names.</summary>
internal readonly record struct IdentifierRow(int RowId, int VideoId);

/// <summary>Reads what Cove added after the stored mark, one page at a time.</summary>
internal sealed class AddedFilesReader(DbContext db)
{
    /// <summary>
    /// At most <paramref name="take"/> of the video files Cove added after <paramref name="after"/>,
    /// oldest first, and by file id among files added at the same instant.
    /// </summary>
    // Cove stores the instant in UTC. A provider that reads it back with no kind gets it marked as UTC
    // rather than shifted by the server's local offset.
    public async Task<IReadOnlyList<AddedVideoFile>> FilesAfterAsync(
        LinkAfterScanMark after, int take, CancellationToken ct)
    {
        var added = await FilesAfter(after)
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

    /// <summary>The last of Cove's video identifier rows, 0 where it has none.</summary>
    public async Task<int> LastIdentifierRowAsync(CancellationToken ct)
        => await db.Set<VideoRemoteId>()
            .MaxAsync(row => (int?)row.Id, ct)
            .ConfigureAwait(false) ?? 0;

    /// <summary>
    /// At most <paramref name="take"/> of the video identifier rows after <paramref name="mark"/>'s row
    /// and up to <paramref name="throughRow"/>, of any metadata source, whose video has a file Cove added
    /// after the setting was turned on. In the order Cove numbered them.
    /// </summary>
    /// <remarks>Empty where the mark has no row yet.</remarks>
    public async Task<IReadOnlyList<IdentifierRow>> IdentifierRowsAfterAsync(
        LinkAfterScanMark mark, int throughRow, int take, CancellationToken ct)
        => await IdentifiedAfter(mark)
            .Where(row => row.Id <= throughRow)
            .OrderBy(row => row.Id)
            .Take(take)
            .Select(row => new IdentifierRow(row.Id, row.VideoId))
            .ToListAsync(ct)
            .ConfigureAwait(false);

    /// <summary>
    /// Whether one of those rows after <paramref name="mark"/>'s row names the video
    /// <paramref name="coveId"/>.
    /// </summary>
    public Task<bool> IdentifiedAfterAsync(LinkAfterScanMark mark, int coveId, CancellationToken ct)
        => IdentifiedAfter(mark).AnyAsync(row => row.VideoId == coveId, ct);

    /// <summary>Whether a file or an identifier row is left after <paramref name="mark"/>.</summary>
    public async Task<bool> AnyAfterAsync(LinkAfterScanMark mark, CancellationToken ct)
        => await FilesAfter(mark).AnyAsync(ct).ConfigureAwait(false)
            || await IdentifiedAfter(mark).AnyAsync(ct).ConfigureAwait(false);

    private IQueryable<VideoFile> FilesAfter(LinkAfterScanMark mark)
    {
        var since = mark.AddedAtUtc.UtcDateTime;
        var afterId = mark.FileId;

        return db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.CreatedAt > since || (file.CreatedAt == since && file.Id > afterId));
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
}
