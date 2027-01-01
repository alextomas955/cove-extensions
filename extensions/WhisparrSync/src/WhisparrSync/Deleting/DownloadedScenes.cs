using Cove.Core.Common;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Paths;

namespace WhisparrSync.Deleting;

/// <summary>
/// One file of a video whose scene Whisparr has or had the file of, or one that such a video had. Cove
/// names a deleted video only by its id, after its files and its scene ids are gone.
/// </summary>
internal sealed class DownloadedFileEntity
{
    /// <summary>
    /// In the source Whisparr reads, or a <see cref="MovieKey"/>. The primary key, with the path.
    /// </summary>
    public string RemoteId { get; set; } = "";

    /// <summary>Where the file is, or was when the video was deleted.</summary>
    public string Path { get; set; } = "";

    public int VideoId { get; set; }

    /// <summary>
    /// Cove's row of the file, which a rename and a merge keep. Null for a row that is older than this
    /// column.
    /// </summary>
    public int? FileId { get; set; }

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

    /// <summary>
    /// Whether the file was renamed or moved in Cove, and Whisparr is still to be told of its place.
    /// </summary>
    public bool ToTell { get; set; }
}

/// <summary>A scene whose video is deleted, with every file that the video had.</summary>
internal sealed record DownloadedScene(string RemoteId, int VideoId, IReadOnlyList<DownloadedFileEntity> Files)
{
    internal IEnumerable<string> Paths => Files.Select(file => file.Path);

    internal IReadOnlyCollection<long> DriveFolders() => [.. Files.Select(file => file.DriveFolderNumber).OfType<long>()];

    // Of this file alone. Another file of the scene can have been on another drive.
    internal long? LibraryFolderOf(string path)
        => Files.FirstOrDefault(file => FilesystemPaths.PathComparer.Equals(file.Path, path))?.LibraryFolderNumber;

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

    public const string Migration010Name = "010_link_files_where_cove_has_them";

    /// <summary>The same string runs on Postgres and on the database the tests use.</summary>
    public const string Migration010UpSql =
        """
        ALTER TABLE whisparrsync_downloaded_files ADD COLUMN to_tell BOOLEAN NOT NULL DEFAULT FALSE;
        CREATE INDEX IF NOT EXISTS ix_whisparrsync_downloaded_files_to_tell
            ON whisparrsync_downloaded_files (video_id) WHERE to_tell;
        DROP TABLE IF EXISTS whisparrsync_linked_scenes;
        ALTER TABLE whisparrsync_files_to_research DROP COLUMN scene_to_link;
        """;
}

/// <summary>
/// Which video has which scene in Whisparr, so that Whisparr can be told once the video or its file has
/// another ID or place, or is deleted.
/// </summary>
internal sealed class DownloadedScenePort(DbContext db, SceneFiles files, SerialGate<DownloadedScenePort> writes)
{
    private DbSet<DownloadedFileEntity> Rows => db.Set<DownloadedFileEntity>();

    private DbSet<DownloadedMovieEntity> Movies => db.Set<DownloadedMovieEntity>();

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
    /// <param name="given">Where Whisparr has the file, for a file that it reports now. Renamer can have moved it
    /// already, and Whisparr is then still to be told.</param>
    internal Task RecordAsync(string remoteId, int videoId, string? given, CancellationToken ct)
        => RecordAsync(remoteId, movie: null, videoId, ct, given: given);

    /// <summary>The same for a movie, which is stored with its files as it is given.</summary>
    internal Task RecordAsync(DownloadedMovieEntity movie, int videoId, string? given, CancellationToken ct)
        => RecordAsync(movie.Key, movie, videoId, ct, given: given);

    /// <summary>
    /// Takes the files of the other videos of the scene, after the one that had it was deleted. Whisparr is
    /// still to be told of them, except of a file that a merge moved.
    /// </summary>
    internal async Task TakeOverAsync(string remoteId, IReadOnlyList<int> videoIds, CancellationToken ct)
    {
        foreach (var videoId in videoIds)
        {
            await RecordAsync(remoteId, movie: null, videoId, ct, tellsOfNewFiles: true).ConfigureAwait(false);
        }
    }

    private Task<bool> RecordAsync(
        string remoteId,
        DownloadedMovieEntity? movie,
        int videoId,
        CancellationToken ct,
        bool tellsOfNewFiles = false,
        string? given = null)
        => writes.RunAsync(
            this,
            async (_, token) =>
            {
                if (!await TakeFilesAsync(remoteId, videoId, tellsOfNewFiles, given, token).ConfigureAwait(false))
                {
                    return false;
                }

                if (movie is not null)
                {
                    await PutAsync(movie, token).ConfigureAwait(false);
                }

                await db.SaveAndForgetAsync(token).ConfigureAwait(false);
                return true;
            },
            ct);

    /// <summary>
    /// Notes the file before Whisparr gets it. If Whisparr is still to be told of it, that stays noted, because
    /// Whisparr can give no answer.
    /// </summary>
    internal Task NoteAboutToBeGivenAsync(string remoteId, int videoId, string path, CancellationToken ct)
        => RecordAsync(remoteId, movie: null, videoId, ct, given: path);

    /// <summary>Notes that Whisparr has the file.</summary>
    /// <returns>Whether Whisparr is still to be told of a file of the video. The file can be renamed at the same
    /// time, and only the place that Whisparr was given counts as told.</returns>
    internal async Task<bool> NoteGivenAsync(string remoteId, int videoId, string path, CancellationToken ct)
    {
        if (await Rows
            .AnyAsync(
                row => row.RemoteId == remoteId
                    && row.VideoId == videoId
                    && row.Path == path
                    && row.FileId != null
                    && !row.IsGone
                    && !row.ToTell,
                ct)
            .ConfigureAwait(false))
        {
            return false;
        }

        await RecordAsync(remoteId, movie: null, videoId, ct, given: path).ConfigureAwait(false);
        await ToldAsync(videoId, [path], ct, remoteId).ConfigureAwait(false);
        return await IsStillToTellAsync(videoId, ct).ConfigureAwait(false);
    }

    /// <summary>Whether Whisparr is still to be told of a file of the video.</summary>
    internal Task<bool> IsStillToTellAsync(int videoId, CancellationToken ct)
        => Rows.AnyAsync(row => row.VideoId == videoId && row.ToTell, ct);

    /// <summary>Whether one of the videos is noted as the one whose file Whisparr has for the scene.</summary>
    internal Task<bool> IsNotedAsync(string remoteId, IReadOnlyCollection<int> videoIds, CancellationToken ct)
        => Rows.AnyAsync(row => row.RemoteId == remoteId && videoIds.Contains(row.VideoId) && !row.IsGone, ct);

    /// <summary>Notes that Whisparr knows these places of the video's files.</summary>
    /// <param name="remoteId">The one scene or movie that was told, or null for each one of the video.</param>
    internal Task ToldAsync(
        int videoId, IReadOnlyCollection<string> paths, CancellationToken ct, string? remoteId = null)
        => paths.Count == 0
            ? Task.CompletedTask
            : writes.RunAsync(
                this,
                (_, token) => Rows
                    .Where(row => row.VideoId == videoId
                        && row.ToTell
                        && paths.Contains(row.Path)
                        && (remoteId == null || row.RemoteId == remoteId))
                    .ExecuteUpdateAsync(row => row.SetProperty(one => one.ToTell, false), token),
                ct);

    // Answers false, and changes nothing, where the video has no file.
    private async Task<bool> TakeFilesAsync(
        string remoteId, int videoId, bool tellsOfNewFiles, string? given, CancellationToken token)
    {
        var held = await FilesOfAsync(videoId, token).ConfigureAwait(false);
        if (held.Count == 0)
        {
            return false;
        }

        var rows = await Rows
            .Where(row => row.RemoteId == remoteId)
            .ToDictionaryAsync(row => row.Path, StringComparer.Ordinal, token)
            .ConfigureAwait(false);
        var known = rows.Values.Select(row => row.FileId).ToHashSet();
        var isElsewhere = given is not null
            && !held.Exists(file => string.Equals(file.Path, given, FilesystemPaths.PathComparison));
        foreach (var file in held)
        {
            if (!rows.TryGetValue(file.Path, out var row))
            {
                row = Rows.Add(new DownloadedFileEntity { RemoteId = remoteId, Path = file.Path }).Entity;
                row.ToTell = tellsOfNewFiles || known.Contains(file.Id);
                rows.Add(file.Path, row);
            }

            // Or a file that got an earlier name again.
            row.ToTell |= isElsewhere || (row.IsGone && FilePathPort.IsThere(file.Path) is true);
            row.FileId = file.Id;
        }

        Settle(rows.Values, held, videoId);
        return true;
    }

    // Removes the rows of files that the video has no more, except those that say a file was deleted or kept.
    private void Settle(IReadOnlyCollection<DownloadedFileEntity> rows, List<FileOfVideo> held, int videoId)
    {
        var oneIsThere = held.Exists(file => FilePathPort.IsThere(file.Path) is true);
        var oneLeft = false;
        foreach (var row in rows)
        {
            var wasThere = !row.IsGone;
            row.VideoId = videoId;

            // The mark is on every row of the scene, also of a file that was gone before. A file that the
            // video has under another name now is not one that was kept from another video.
            row.IsKept = row.IsKept && !row.IsGone && !held.Exists(file => file.Id == row.FileId);
            if (row.IsKept)
            {
                // Its video is deleted, so Whisparr is told of that and not of its place.
                row.ToTell = false;
                continue;
            }

            files.Note(row, oneIsThere);
            if (!held.Exists(file => file.Path == row.Path))
            {
                row.ToTell = false;
                oneLeft |= wasThere;
                if (!row.IsGone)
                {
                    Rows.Remove(row);
                }
            }
        }

        // Whisparr can record the file that left, and downloads the scene again once that file is gone.
        foreach (var row in rows.Where(row => oneLeft && held.Exists(file => file.Path == row.Path)))
        {
            row.ToTell = true;
        }
    }

    private Task<List<FileOfVideo>> FilesOfAsync(int videoId, CancellationToken ct)
        => db.Set<VideoFile>()
            .Where(file => file.VideoId == videoId)
            .Select(file => new FileOfVideo(file.Id, file.Path))
            .ToListAsync(ct);

    private sealed record FileOfVideo(int Id, string Path);

    private async Task PutAsync(DownloadedMovieEntity movie, CancellationToken ct)
        => db.Entry(movie).State = await Movies.AnyAsync(row => row.Key == movie.Key, ct).ConfigureAwait(false)
            ? EntityState.Modified
            : EntityState.Added;

    /// <summary>Follows files that were renamed, moved, added or replaced in Cove.</summary>
    /// <remarks>
    /// A merge in Cove gives the files of a deleted video to this one, which can have another id than the
    /// scene that Whisparr got the file for. So only the file says it. It is known by Cove's row of it,
    /// because Renamer can have renamed it before this runs. For a movie, its path counts where Cove has that
    /// row no more, unless it is an earlier name. For a scene it does not: another file can have the path by
    /// then, and the scene would be unmonitored for it.
    /// </remarks>
    internal async Task VideoSavedAsync(int videoId, CancellationToken ct)
    {
        var held = await FilesOfAsync(videoId, ct).ConfigureAwait(false);
        int[] fileIds = [.. held.Select(file => file.Id)];
        string[] paths = [.. held.Select(file => file.Path)];
        var own = await Rows
            .Where(row => row.VideoId == videoId)
            .Select(row => row.RemoteId)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var isMovie = own.Exists(MovieKey.Is);
        var merged = await Deleted
            .Where(row => fileIds.Contains(row.FileId!.Value)
                || (!row.IsGone
                    && paths.Contains(row.Path)
                    && !db.Set<VideoFile>().Any(file => file.Id == row.FileId)
                    && (isMovie || Movies.Any(movie => movie.Key == row.RemoteId))))
            .Select(row => row.RemoteId)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        foreach (var remoteId in own.Union(merged))
        {
            await RecordAsync(remoteId, videoId, given: null, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Takes the files as those of the scene that the video has now.</summary>
    /// <remarks>
    /// The rows are moved and not made anew. What is noted of a drive cannot be read again while the file is
    /// not there, and without it nothing tells a deleted file from one whose drive is away.
    /// </remarks>
    internal Task MoveAsync(
        string oldRemoteId, string remoteId, int videoId, bool isStillToTell, CancellationToken ct)
        => writes.RunAsync(
            this,
            async (_, token) =>
            {
                var old = RowsOf(new DownloadedScene(oldRemoteId, videoId, []));
                var held = old.Where(row => db.Set<VideoFile>()
                    .Any(file => file.VideoId == videoId && file.Id == row.FileId));
                await Rows
                    .Where(row => row.RemoteId == remoteId && held.Any(one => one.Path == row.Path))
                    .ExecuteDeleteAsync(token)
                    .ConfigureAwait(false);
                await held
                    .ExecuteUpdateAsync(
                        row => row.SetProperty(one => one.RemoteId, remoteId)
                            .SetProperty(one => one.ToTell, one => one.ToTell || isStillToTell),
                        token)
                    .ConfigureAwait(false);
                return await old.ExecuteDeleteAsync(token).ConfigureAwait(false);
            },
            ct);

    /// <summary>Whether <paramref name="videoId"/>, or any video where it is null, left a scene.</summary>
    internal Task<bool> AnyDeletedAsync(int? videoId, CancellationToken ct)
        => (videoId is { } one ? Deleted.Where(row => row.VideoId == one) : Deleted).AnyAsync(ct);

    internal Task<int> CountDeletedAsync(CancellationToken ct)
        => Deleted.Select(row => row.RemoteId).Distinct().CountAsync(ct);

    /// <summary>Whether no import took the scene for another video since it was read.</summary>
    internal Task<bool> IsUntouchedAsync(DownloadedScene scene, CancellationToken ct)
        => RowsOf(scene).AnyAsync(ct);

    /// <summary>The earlier names of the scene's files that Cove has another file under now.</summary>
    internal async Task<IReadOnlyList<string>> NamesReusedAsync(DownloadedScene scene, CancellationToken ct)
        => await RowsOf(scene)
            .Where(row => row.IsGone
                && db.Set<VideoFile>().Any(file => file.Path == row.Path && file.Id != row.FileId))
            .Select(row => row.Path)
            .ToListAsync(ct)
            .ConfigureAwait(false);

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

    internal Task KeepAsync(DownloadedScene scene, CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, token) => RowsOf(scene).ExecuteUpdateAsync(row => row.SetProperty(one => one.IsKept, true), token),
            ct);

    internal Task ForgetAsync(DownloadedScene scene, CancellationToken ct)
        => ForgetAsync(RowsOf(scene), ct);

    /// <summary>Notes when the video of the scene was deleted, or when it got another ID.</summary>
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

    /// <summary>Whether the video of one of these was deleted or got another ID at <paramref name="at"/> or
    /// later.</summary>
    /// <remarks>
    /// Nothing is allowed for a difference between the clocks of Cove and Whisparr. A scene that is
    /// downloaded again soon after the delete would then not be imported.
    /// </remarks>
    internal Task<bool> WasDeletedSinceAsync(
        IReadOnlyCollection<string> remoteIds, DateTimeOffset at, CancellationToken ct)
        => db.Set<DeletedSceneEntity>()
            .AnyAsync(row => remoteIds.Contains(row.RemoteId) && row.DeletedAtUtcTicks >= at.UtcTicks, ct);

    /// <summary>Forgets the deletes that are older than every import the backstop reads from now on.</summary>
    internal Task ForgetDeletedBeforeAsync(DateTimeOffset at, CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, token) => db.Set<DeletedSceneEntity>()
                .Where(row => row.DeletedAtUtcTicks < at.UtcTicks)
                .ExecuteDeleteAsync(token),
            ct);

    /// <summary>Forgets the scenes whose file the user kept.</summary>
    // Every row of such a scene. The rest alone would say that all of its files were deleted.
    internal Task ForgetKeptAsync(CancellationToken ct)
        => ForgetAsync(
            Deleted.Where(row => Rows.Any(
                kept => kept.IsKept && kept.RemoteId == row.RemoteId && kept.VideoId == row.VideoId)),
            ct);

    // A movie goes with its last file. A later download of it is a new video, which gets its details.
    private Task<int> ForgetAsync(IQueryable<DownloadedFileEntity> rows, CancellationToken ct)
        => writes.RunAsync(
            this,
            async (_, token) =>
            {
                await rows.ExecuteDeleteAsync(token).ConfigureAwait(false);
                return await Movies
                    .Where(movie => !Rows.Any(row => row.RemoteId == movie.Key))
                    .ExecuteDeleteAsync(token)
                    .ConfigureAwait(false);
            },
            ct);

    // Not where an import took the scene for another video meanwhile.
    private IQueryable<DownloadedFileEntity> RowsOf(DownloadedScene scene)
        => Rows.Where(row => row.RemoteId == scene.RemoteId && row.VideoId == scene.VideoId);

    private static IReadOnlyList<DownloadedScene> ByScene(IEnumerable<DownloadedFileEntity> rows)
        => [.. rows
            .GroupBy(row => (row.RemoteId, row.VideoId))
            .Select(scene => new DownloadedScene(scene.Key.RemoteId, scene.Key.VideoId, [.. scene]))];
}
