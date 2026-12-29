using Cove.Core.Common;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Paths;

namespace WhisparrSync.Deleting;

/// <summary>
/// One file of a video whose scene Whisparr downloaded into the library, or one that such a video had.
/// Cove names a deleted video only by its id, after its files and its scene ids are gone.
/// </summary>
internal sealed class DownloadedFileEntity
{
    /// <summary>In the source Whisparr reads. The primary key, with the path.</summary>
    public string RemoteId { get; set; } = "";

    /// <summary>Where the file is, or was when the video was deleted.</summary>
    public string Path { get; set; } = "";

    public int VideoId { get; set; }

    /// <summary>
    /// The number of the folder that the drive with the file can be mounted at, when the file was last
    /// seen there. Null where the folder has none.
    /// </summary>
    public long? DriveFolderNumber { get; set; }

    /// <summary>
    /// The number of the library path at that time. Null where the folder above was on another drive, so
    /// that it can go away while the library path stays.
    /// </summary>
    public long? LibraryFolderNumber { get; set; }

    /// <summary>
    /// Whether the file was seen to be gone, with its drive connected, while the video had another file.
    /// Stored, because the drive or the folder can be away by the time a job looks. Whisparr can name the
    /// path for longer than Cove does.
    /// </summary>
    public bool IsGone { get; set; }

    /// <summary>
    /// Whether a file of the scene stayed when its video was deleted. Stored, because the file can have
    /// another name by the time a job looks for it.
    /// </summary>
    public bool IsKept { get; set; }
}

/// <summary>A scene whose video is deleted, with every file that the video had.</summary>
internal sealed record DownloadedScene(string RemoteId, int VideoId, IReadOnlyList<DownloadedFileEntity> Files)
{
    internal IEnumerable<string> Paths => Files.Select(file => file.Path);

    internal IReadOnlyCollection<long> DriveFolders() => [.. Files.Select(file => file.DriveFolderNumber).OfType<long>()];

    internal bool IsGone(string path)
        => Files.Any(file => file.IsGone && FilesystemPaths.PathComparer.Equals(file.Path, path));

    internal bool IsKept => Files.Any(file => file.IsKept);
}

internal static class DownloadedFileSchema
{
    public const string TableName = "whisparrsync_downloaded_files";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied. A schema change is a new
    /// migration with a new name.
    /// </summary>
    public const string Migration005Name = "005_create_whisparrsync_downloaded_files";

    /// <summary>The same string runs on Postgres and on the database the tests use.</summary>
    public const string Migration005UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_downloaded_files (
            remote_id             TEXT NOT NULL,
            path                  TEXT NOT NULL,
            video_id              INTEGER NOT NULL,
            drive_folder_number   BIGINT,
            library_folder_number BIGINT,
            is_gone               BOOLEAN NOT NULL,
            is_kept               BOOLEAN NOT NULL,
            PRIMARY KEY (remote_id, path)
        );
        CREATE INDEX IF NOT EXISTS ix_whisparrsync_downloaded_files_video_id
            ON whisparrsync_downloaded_files (video_id);
        """;
}

/// <summary>
/// Which video has which downloaded scene, so that Whisparr can be told once the video and its files
/// are deleted. A file that Cove linked needs no row, because its link names the scene.
/// </summary>
internal sealed class DownloadedScenePort(DbContext db, SceneFiles files, SerialGate<DownloadedScenePort> writes)
{
    private DbSet<DownloadedFileEntity> Rows => db.Set<DownloadedFileEntity>();

    // The rows whose video Cove has no more.
    private IQueryable<DownloadedFileEntity> Deleted
        => Rows.AsNoTracking().Where(row => !db.Set<Video>().Any(video => video.Id == row.VideoId));

    /// <summary>
    /// Takes the files that the video has now as the files of the scene. Of the earlier ones, only those
    /// stay that are known to be gone, or that the user kept from another video.
    /// </summary>
    /// <remarks>
    /// An import and the event of its own change to the video can come here at the same time, so one
    /// writes after the other.
    /// </remarks>
    internal Task RecordAsync(string remoteId, int videoId, CancellationToken ct)
        => writes.RunAsync(
            this,
            async (_, token) =>
            {
                var paths = await db.Set<VideoFile>()
                    .Where(file => file.VideoId == videoId)
                    .Select(file => file.Path)
                    .Distinct()
                    .ToListAsync(token)
                    .ConfigureAwait(false);
                if (paths.Count == 0)
                {
                    return false;
                }

                var rows = await Rows
                    .Where(row => row.RemoteId == remoteId)
                    .ToDictionaryAsync(row => row.Path, StringComparer.Ordinal, token)
                    .ConfigureAwait(false);
                foreach (var path in paths.Where(path => !rows.ContainsKey(path)))
                {
                    rows.Add(path, Rows.Add(new DownloadedFileEntity { RemoteId = remoteId, Path = path }).Entity);
                }

                var oneIsThere = paths.Exists(path => FilePathPort.IsThere(path) is true);
                foreach (var row in rows.Values)
                {
                    var isOfTheVideo = paths.Contains(row.Path);
                    row.VideoId = videoId;

                    // The mark is on every row of the scene, also of a file that was gone before.
                    row.IsKept = row.IsKept && !row.IsGone && !isOfTheVideo;
                    if (row.IsKept)
                    {
                        continue;
                    }

                    files.Note(row, oneIsThere);
                    if (!isOfTheVideo && !row.IsGone)
                    {
                        Rows.Remove(row);
                    }
                }

                await db.SaveAndForgetAsync(token).ConfigureAwait(false);
                return true;
            },
            ct);

    /// <summary>Follows files that were renamed, moved, added or replaced in Cove.</summary>
    internal async Task VideoSavedAsync(int videoId, CancellationToken ct)
    {
        var scenes = await Rows
            .Where(row => row.VideoId == videoId)
            .Select(row => row.RemoteId)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        foreach (var remoteId in scenes)
        {
            await RecordAsync(remoteId, videoId, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Whether <paramref name="videoId"/>, or any video where it is null, left a scene.</summary>
    internal Task<bool> AnyDeletedAsync(int? videoId, CancellationToken ct)
        => (videoId is { } one ? Deleted.Where(row => row.VideoId == one) : Deleted).AnyAsync(ct);

    internal Task<int> CountDeletedAsync(CancellationToken ct)
        => Deleted.Select(row => row.RemoteId).Distinct().CountAsync(ct);

    /// <summary>Whether no import took the scene for another video since it was read.</summary>
    internal Task<bool> IsUntouchedAsync(DownloadedScene scene, CancellationToken ct)
        => RowsOf(scene).AnyAsync(ct);

    /// <summary>The scenes that the deleted video had.</summary>
    internal async Task<IReadOnlyList<DownloadedScene>> LeftByAsync(int videoId, CancellationToken ct)
        => ByScene(await Deleted
            .Where(row => row.VideoId == videoId)
            .ToListAsync(ct)
            .ConfigureAwait(false));

    /// <summary>The next scenes after <paramref name="after"/>, by scene id.</summary>
    internal async Task<IReadOnlyList<DownloadedScene>> DeletedAfterAsync(
        string after, int atMost, CancellationToken ct)
    {
        var next = Deleted
            .Where(row => row.RemoteId.CompareTo(after) > 0)
            .Select(row => row.RemoteId)
            .Distinct()
            .OrderBy(remoteId => remoteId)
            .Take(atMost);
        return ByScene(await Deleted
            .Where(row => next.Contains(row.RemoteId))
            .OrderBy(row => row.RemoteId)
            .ToListAsync(ct)
            .ConfigureAwait(false));
    }

    /// <summary>
    /// Which of these scenes have a row whose video is deleted, and whether a file of the scene was kept.
    /// </summary>
    internal async Task<IReadOnlyDictionary<string, bool>> DeletedAmongAsync(
        IReadOnlyList<string> remoteIds, CancellationToken ct)
        => ByScene(await Deleted
            .Where(row => remoteIds.Contains(row.RemoteId))
            .ToListAsync(ct)
            .ConfigureAwait(false))
            .ToDictionary(scene => scene.RemoteId, scene => scene.IsKept, StringComparer.Ordinal);

    internal Task KeepAsync(DownloadedScene scene, CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, token) => RowsOf(scene).ExecuteUpdateAsync(row => row.SetProperty(one => one.IsKept, true), token),
            ct);

    internal Task ForgetAsync(DownloadedScene scene, CancellationToken ct)
        => writes.RunAsync(this, (_, token) => RowsOf(scene).ExecuteDeleteAsync(token), ct);

    /// <summary>Notes when the video of the scene was deleted.</summary>
    /// <param name="keepsEarlier">For a caller that does not know when that was. An earlier note then
    /// stays. Otherwise the last delete counts.</param>
    internal Task NoteDeletedAsync(string remoteId, DateTimeOffset at, bool keepsEarlier, CancellationToken ct)
        => writes.RunAsync(
            this,
            async (_, token) =>
            {
                var noted = db.Set<DeletedSceneEntity>();
                var row = await noted.FindAsync([remoteId], token).ConfigureAwait(false);
                if (row is null)
                {
                    noted.Add(new DeletedSceneEntity { RemoteId = remoteId, DeletedAtUtcTicks = at.UtcTicks });
                }
                else if (!keepsEarlier)
                {
                    row.DeletedAtUtcTicks = at.UtcTicks;
                }

                await db.SaveAndForgetAsync(token).ConfigureAwait(false);
                return true;
            },
            ct);

    /// <summary>Whether the video of the scene was deleted at <paramref name="at"/> or later.</summary>
    /// <remarks>
    /// Nothing is allowed for a difference between the clocks of Cove and Whisparr. A scene that is
    /// downloaded again soon after the delete would then not be imported.
    /// </remarks>
    internal Task<bool> WasDeletedSinceAsync(string remoteId, DateTimeOffset at, CancellationToken ct)
        => db.Set<DeletedSceneEntity>()
            .AnyAsync(row => row.RemoteId == remoteId && row.DeletedAtUtcTicks >= at.UtcTicks, ct);

    /// <summary>Forgets the deletes that are older than every import the backstop reads from now on.</summary>
    internal Task ForgetDeletedBeforeAsync(DateTimeOffset at, CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, token) => db.Set<DeletedSceneEntity>()
                .Where(row => row.DeletedAtUtcTicks < at.UtcTicks)
                .ExecuteDeleteAsync(token),
            ct);

    // Every row of such a scene. The rest alone would say that all of its files were deleted.
    internal Task ForgetKeptAsync(CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, token) => Deleted
                .Where(row => Rows.Any(
                    kept => kept.IsKept && kept.RemoteId == row.RemoteId && kept.VideoId == row.VideoId))
                .ExecuteDeleteAsync(token),
            ct);

    // Not where an import took the scene for another video meanwhile.
    private IQueryable<DownloadedFileEntity> RowsOf(DownloadedScene scene)
        => Rows.Where(row => row.RemoteId == scene.RemoteId && row.VideoId == scene.VideoId);

    private static IReadOnlyList<DownloadedScene> ByScene(IEnumerable<DownloadedFileEntity> rows)
        => [.. rows
            .GroupBy(row => (row.RemoteId, row.VideoId))
            .Select(scene => new DownloadedScene(scene.Key.RemoteId, scene.Key.VideoId, [.. scene]))];
}
