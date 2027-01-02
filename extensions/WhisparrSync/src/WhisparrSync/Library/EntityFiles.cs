using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;

namespace WhisparrSync.Library;

/// <summary>A video, and the studio or performer it was read for.</summary>
internal sealed record EntityVideo
{
    internal int EntityId { get; init; }

    internal int VideoId { get; init; }
}

internal readonly record struct LibraryFilePlace(string Folder, string Path);

/// <summary>
/// Answers a query for the database to count, or one file, never a collection, because a library
/// reaches millions of files.
/// </summary>
internal sealed class EntityFiles(DbContext db)
{
    internal IQueryable<VideoFile> FilesOf(WhisparrEntityKind kind, int coveId)
    {
        var videos = VideoIdsOf(db, kind, coveId);
        return db.Set<VideoFile>().Where(file => videos.Any(id => id == file.VideoId));
    }

    internal IQueryable<VideoFile> FilesOf(int videoId)
        => db.Set<VideoFile>().Where(file => file.VideoId == videoId);

    /// <summary>
    /// The folder of the first file in path order, or null where the library holds no file for the
    /// video.
    /// </summary>
    internal Task<string?> FolderOfAsync(int videoId, CancellationToken ct)
        => FilesOf(videoId)
            .Join(
                db.Set<Folder>(),
                file => file.ParentFolderId,
                folder => folder.Id,
                (file, folder) => new { file.Path, Folder = folder.Path })
            .OrderBy(file => file.Path)
            .Select(file => file.Folder)
            .FirstOrDefaultAsync(ct);

    /// <summary>Every file of a few videos.</summary>
    internal async Task<IReadOnlyList<string>> PathsOfAsync(IReadOnlyList<int> videoIds, CancellationToken ct)
        => await db.Set<VideoFile>()
            .Where(file => file.VideoId != null && videoIds.Contains(file.VideoId.Value))
            .Select(file => file.Path)
            .ToListAsync(ct)
            .ConfigureAwait(false);

    /// <summary>Null where that row is gone or is no longer a file of the video.</summary>
    internal Task<LibraryFilePlace?> PlaceOfFileAsync(int videoId, int fileId, CancellationToken ct)
        => FilesOf(videoId)
            .Where(file => file.Id == fileId)
            .Join(
                db.Set<Folder>(),
                file => file.ParentFolderId,
                folder => folder.Id,
                (file, folder) => (LibraryFilePlace?)new LibraryFilePlace(folder.Path, file.Path))
            .FirstOrDefaultAsync(ct);

    internal static IQueryable<int> VideoIdsOf(DbContext db, WhisparrEntityKind kind, int coveId)
        => VideosOf(db, kind).Where(video => video.EntityId == coveId).Select(video => video.VideoId);

    /// <summary>A video with several performers comes once for each of them.</summary>
    internal static IQueryable<EntityVideo> VideosOf(DbContext db, WhisparrEntityKind kind)
        => kind switch
        {
            WhisparrEntityKind.Studio => db.Set<Video>()
                .Where(video => video.StudioId != null)
                .Select(video => new EntityVideo { EntityId = video.StudioId!.Value, VideoId = video.Id }),
            WhisparrEntityKind.Performer => db.Set<VideoPerformer>()
                .Select(linked => new EntityVideo { EntityId = linked.PerformerId, VideoId = linked.VideoId }),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };
}
