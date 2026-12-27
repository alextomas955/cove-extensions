using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;

namespace WhisparrSync.Library;

/// <summary>Where one library file is: its folder and its full path.</summary>
internal readonly record struct LibraryFilePlace(string Folder, string Path);

/// <summary>The files of one entity or of one video.</summary>
/// <remarks>
/// Files are answered as a query for the database to count, or one at a time, never as a collection: a
/// library reaches millions of files, so a materialized answer would grow with the library.
/// </remarks>
// Binds the base DbContext because this extension compiles against the host's entity assembly but
// not against the assembly its context lives in, and the host registers that context resolvable as
// the base type.
internal sealed class EntityFiles(DbContext db)
{
    /// <summary>The files of the videos the entity holds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind this product expresses.
    /// </exception>
    internal IQueryable<VideoFile> FilesOf(WhisparrEntityKind kind, int coveId)
    {
        var videos = VideoIdsOf(db, kind, coveId);
        return db.Set<VideoFile>().Where(file => videos.Any(id => id == file.VideoId));
    }

    /// <summary>The files of one video.</summary>
    /// <remarks>
    /// A caller adding a single scene has no owning entity in hand, and a studio split across roots
    /// would place the scene where most of the studio's other files sit rather than where this scene's
    /// file sits.
    /// </remarks>
    internal IQueryable<VideoFile> FilesOf(int videoId)
        => db.Set<VideoFile>().Where(file => file.VideoId == videoId);

    /// <summary>
    /// The folder the first of the files of <paramref name="videoId"/> sits in, in path order, or null
    /// where the library holds no file for it.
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

    /// <summary>
    /// Where the file at the row <paramref name="fileId"/> is now, or null where that row is gone or is
    /// no longer a file of <paramref name="videoId"/>.
    /// </summary>
    internal Task<LibraryFilePlace?> PlaceOfFileAsync(int videoId, int fileId, CancellationToken ct)
        => FilesOf(videoId)
            .Where(file => file.Id == fileId)
            .Join(
                db.Set<Folder>(),
                file => file.ParentFolderId,
                folder => folder.Id,
                (file, folder) => (LibraryFilePlace?)new LibraryFilePlace(folder.Path, file.Path))
            .FirstOrDefaultAsync(ct);

    // A studio's videos are reached through the column they carry; a performer's through the join
    // table, which holds no studio row. Neither query reaches the other's entity.
    internal static IQueryable<int> VideoIdsOf(DbContext db, WhisparrEntityKind kind, int coveId)
        => kind switch
        {
            WhisparrEntityKind.Studio => db.Set<Video>()
                .Where(video => video.StudioId == coveId)
                .Select(video => video.Id),
            WhisparrEntityKind.Performer => db.Set<VideoPerformer>()
                .Where(linked => linked.PerformerId == coveId)
                .Select(linked => linked.VideoId),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };
}
