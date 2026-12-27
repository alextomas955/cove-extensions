using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Options;

namespace WhisparrSync.Linking;

/// <summary>
/// <c>At</c> is the position of the job once it has passed the entry. A null <c>VideoId</c> is a
/// file that belongs to no video.
/// </summary>
internal readonly record struct AddedEntry<TCursor>(int? VideoId, TCursor At);

internal sealed class AddedFilesReader(DbContext db)
{
    /// <summary>Oldest first, and by file id among files added at the same instant.</summary>
    // Cove stores the instant in UTC. A provider that reads it back with no kind gets it marked as
    // UTC, because a conversion would shift it by the server's local offset.
    public async Task<IReadOnlyList<AddedEntry<AddedFileCursor>>> FilesAfterAsync(
        AddedFileCursor after, int take, CancellationToken ct)
    {
        var added = await FilesAfter(after)
            .OrderBy(file => file.CreatedAt)
            .ThenBy(file => file.Id)
            .Take(take)
            .Select(file => new { file.Id, file.VideoId, file.CreatedAt })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. added.Select(file => new AddedEntry<AddedFileCursor>(
            file.VideoId,
            new AddedFileCursor
            {
                AddedAtUtc = new DateTimeOffset(DateTime.SpecifyKind(file.CreatedAt, DateTimeKind.Utc)),
                FileId = file.Id,
            }))];
    }

    /// <summary>0 where Cove has none.</summary>
    public async Task<int> LastIdentifierRowAsync(CancellationToken ct)
        => await db.Set<VideoRemoteId>()
            .MaxAsync(row => (int?)row.Id, ct)
            .ConfigureAwait(false) ?? 0;

    /// <summary>
    /// The rows after <paramref name="after"/> and up to <paramref name="throughRow"/>, of any
    /// metadata source, whose video has a file Cove added after <paramref name="since"/>. In the
    /// order Cove numbered them.
    /// </summary>
    public async Task<IReadOnlyList<AddedEntry<IdentifierCursor>>> IdentifierRowsAfterAsync(
        IdentifierCursor after, DateTimeOffset since, int throughRow, int take, CancellationToken ct)
        => await IdentifiedAfter(after, since)
            .Where(row => row.Id <= throughRow)
            .OrderBy(row => row.Id)
            .Take(take)
            .Select(row => new AddedEntry<IdentifierCursor>(row.VideoId, new IdentifierCursor { RowId = row.Id }))
            .ToListAsync(ct)
            .ConfigureAwait(false);

    /// <summary>
    /// Whether one of those rows after <paramref name="mark"/>'s row names the video. False where
    /// the mark has no row yet.
    /// </summary>
    public Task<bool> IdentifiedAfterAsync(LinkAfterScanMark mark, int coveId, CancellationToken ct)
        => IdentifiedAfter(mark).AnyAsync(row => row.VideoId == coveId, ct);

    public async Task<bool> AnyAfterAsync(LinkAfterScanMark mark, CancellationToken ct)
        => await FilesAfter(mark.Files).AnyAsync(ct).ConfigureAwait(false)
            || await IdentifiedAfter(mark).AnyAsync(ct).ConfigureAwait(false);

    private IQueryable<VideoFile> FilesAfter(AddedFileCursor after)
    {
        var since = after.AddedAtUtc.UtcDateTime;
        var afterId = after.FileId;

        return db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.CreatedAt > since || (file.CreatedAt == since && file.Id > afterId));
    }

    private IQueryable<VideoRemoteId> IdentifiedAfter(LinkAfterScanMark mark)
        => IdentifiedAfter(mark.Identified, mark.SinceUtc);

    private IQueryable<VideoRemoteId> IdentifiedAfter(IdentifierCursor? after, DateTimeOffset sinceUtc)
    {
        var afterRow = after?.RowId;
        var since = sinceUtc.UtcDateTime;
        var files = db.Set<VideoFile>();

        return db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => row.Id > afterRow
                && files.Any(file => file.VideoId == row.VideoId && file.CreatedAt > since));
    }
}
