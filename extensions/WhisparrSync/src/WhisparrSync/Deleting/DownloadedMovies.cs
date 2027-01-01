using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Deleting;

/// <summary>
/// A movie that Whisparr downloaded. Which video it is, is said by the rows of its files, which stand
/// under <see cref="Key"/>.
/// </summary>
internal sealed class DownloadedMovieEntity
{
    /// <summary>As <see cref="MovieKey"/> makes it. It stays when the foreign id changes.</summary>
    public string Key { get; set; } = "";

    /// <summary>The one Whisparr used last.</summary>
    public string ForeignId { get; set; } = "";

    public int? TmdbId { get; set; }

    /// <summary>The Whisparr that <see cref="InstanceId"/> is from.</summary>
    public string? Instance { get; set; }

    public int? InstanceId { get; set; }

    /// <summary>
    /// Whether the history check is still to fill in the video. Once it has, nothing that the user
    /// removes comes back.
    /// </summary>
    public bool AwaitsDetails { get; set; }

    internal AskedMovie AskedOf(WhisparrBinding whisparr)
        => new(ForeignId, TmdbId, Instance == whisparr.Instance ? InstanceId : null);
}

/// <summary>
/// What a movie is stored under in the tables of scenes. No scene id has this form, so a read of scenes
/// never finds a movie, and the other way around.
/// </summary>
internal static class MovieKey
{
    private const string Prefix = "movie:";

    internal static string Of(string foreignId) => Prefix + foreignId;

    internal static bool Is(string storedId) => storedId.StartsWith(Prefix, StringComparison.Ordinal);
}

internal static class DownloadedMovieSchema
{
    public const string TableName = "whisparrsync_downloaded_movies";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied. A schema change is a new
    /// migration with a new name.
    /// </summary>
    public const string Migration009Name = "009_create_whisparrsync_downloaded_movies";

    /// <summary>
    /// The same string runs on Postgres and on the database the tests use. The indexes find the files of a
    /// merged movie each time that Cove saves a video.
    /// </summary>
    public const string Migration009UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_downloaded_movies (
            movie_key      TEXT NOT NULL,
            foreign_id     TEXT NOT NULL,
            tmdb_id        INTEGER,
            instance       TEXT,
            instance_id    INTEGER,
            awaits_details BOOLEAN NOT NULL,
            PRIMARY KEY (movie_key)
        );
        ALTER TABLE whisparrsync_downloaded_files ADD COLUMN file_id INTEGER;
        CREATE INDEX IF NOT EXISTS ix_whisparrsync_downloaded_files_file_id
            ON whisparrsync_downloaded_files (file_id);
        CREATE INDEX IF NOT EXISTS ix_whisparrsync_downloaded_files_path
            ON whisparrsync_downloaded_files (path);
        """;
}

/// <summary>Which video is which downloaded movie. <see cref="DownloadedScenePort"/> writes it.</summary>
internal sealed class DownloadedMoviePort(DbContext db)
{
    private DbSet<DownloadedMovieEntity> Movies => db.Set<DownloadedMovieEntity>();

    private IQueryable<DownloadedFileEntity> Files
        => db.Set<DownloadedFileEntity>().AsNoTracking().Where(row => Movies.Any(movie => movie.Key == row.RemoteId));

    /// <summary>The videos that are movies, for a query that leaves them out.</summary>
    internal IQueryable<int> VideoIds => Files.Select(row => row.VideoId);

    /// <summary>The keys of the movies among these videos.</summary>
    internal IQueryable<string> KeysOf(IQueryable<int> videos)
        => Files.Where(row => videos.Any(video => video == row.VideoId)).Select(row => row.RemoteId).Distinct();

    /// <summary>
    /// The ids of the library's scenes. A video that is a movie has none here, also where it has the id of a
    /// scene: its file is not the file of that scene.
    /// </summary>
    internal IQueryable<VideoRemoteId> SceneIdentities
        => db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => !VideoIds.Any(movie => movie == row.VideoId));

    /// <summary>
    /// The movie as it is stored, with the ids that <paramref name="movie"/> names, or a new one. Neither is
    /// saved.
    /// </summary>
    /// <remarks>
    /// Whisparr's own id of the entry never names a movie here. A Whisparr that is installed again gives
    /// the same ids to other movies, and a file would then go to the wrong video.
    /// </remarks>
    internal async Task<DownloadedMovieEntity> FindAsync(
        WhisparrMovie movie, string? instance, CancellationToken ct)
    {
        var found = await Movies
            .AsNoTracking()
            .Where(row => row.ForeignId == movie.ForeignId
                || (movie.TmdbId != null && row.TmdbId == movie.TmdbId))
            .OrderBy(row => row.Key)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false)
            ?? new DownloadedMovieEntity { Key = MovieKey.Of(movie.ForeignId) };
        found.ForeignId = movie.ForeignId;
        found.TmdbId = movie.TmdbId ?? found.TmdbId;
        found.Instance = instance;
        found.InstanceId = movie.InstanceId;
        return found;
    }

    /// <summary>
    /// What Whisparr has of these movies, by key. One without an entry is not in Whisparr, or is stored no
    /// more. Null where Whisparr did not say.
    /// </summary>
    internal async Task<IReadOnlyDictionary<string, WhisparrHeldMovie>?> ReadHeldAsync(
        IReadOnlyCollection<string> keys, WhisparrTarget target, CancellationToken ct)
    {
        var held = new Dictionary<string, WhisparrHeldMovie>(StringComparer.Ordinal);
        List<DownloadedMovieEntity> stored = keys.Count == 0
            ? []
            : await Movies.AsNoTracking().Where(row => keys.Contains(row.Key)).ToListAsync(ct).ConfigureAwait(false);
        if (stored.Count == 0)
        {
            return held;
        }

        var read = target.CountedWhereRead(
            await target.Instance
                .ReadMoviesAsync([.. stored.Select(movie => movie.AskedOf(target.Binding))], ct)
                .ConfigureAwait(false));
        if (read.Value is not { } found)
        {
            return null;
        }

        foreach (var movie in stored)
        {
            if (found.GetValueOrDefault(movie.AskedOf(target.Binding)) is { } one)
            {
                held.Add(movie.Key, one);
            }
        }

        return held;
    }

    /// <summary>Whether Whisparr is to be told of a file of a movie that was renamed or moved in Cove.</summary>
    /// <param name="videoId">Null for every video.</param>
    /// <param name="ct">Cancels the read.</param>
    internal Task<bool> AnyMovedAsync(int? videoId, CancellationToken ct)
        => (videoId is { } one ? Moved.Where(row => row.VideoId == one) : Moved).AnyAsync(ct);

    /// <summary>The first of those movies after <paramref name="after"/>, by key.</summary>
    internal Task<string?> MovedAfterAsync(string after, CancellationToken ct)
        => Moved
            .Select(row => row.RemoteId)
            .Where(key => key.CompareTo(after) > 0)
            .OrderBy(key => key)
            .FirstOrDefaultAsync(ct);

    // Not of a deleted video, which another job tells Whisparr of.
    private IQueryable<DownloadedFileEntity> Moved
        => Files.Where(row => row.ToTell && db.Set<VideoFile>().Any(file => file.VideoId == row.VideoId));

    /// <summary>
    /// The movies among these videos, by video. A video that the caller may not see is left out by Cove's
    /// own filter on videos.
    /// </summary>
    internal async Task<IReadOnlyDictionary<int, DownloadedMovieEntity>> OfVideosAsync(
        IReadOnlyCollection<int> videoIds, CancellationToken ct)
        => (await Files
                .Where(row => videoIds.Contains(row.VideoId) && db.Set<Video>().Any(video => video.Id == row.VideoId))
                .Join(Movies.AsNoTracking(), row => row.RemoteId, movie => movie.Key, (row, movie) => new { row.VideoId, movie })
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .GroupBy(found => found.VideoId)
            .ToDictionary(
                found => found.Key,
                found => found.Select(one => one.movie).MinBy(movie => movie.Key, StringComparer.Ordinal)!);

    /// <summary>
    /// The video of the movie. Where that one is deleted, the one video that has a file of the movie now,
    /// which is what a merge in Cove leaves. Null where there is none, or where nothing tells two apart.
    /// </summary>
    internal async Task<int?> VideoOfAsync(string key, CancellationToken ct)
    {
        if (await Files
            .Where(row => row.RemoteId == key && db.Set<Video>().Any(video => video.Id == row.VideoId))
            .Select(row => (int?)row.VideoId)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false) is { } own)
        {
            return own;
        }

        return (await OwnersAsync([key], ct).ConfigureAwait(false))[key].Take(2).ToList() is [var one] ? one : null;
    }

    /// <summary>
    /// The videos that have a file of these now, whatever id they have in Cove.
    /// </summary>
    /// <remarks>
    /// By Cove's row of the file, because a rename and a merge keep it. The path counts where Cove has that
    /// row no more, and only where the file or the video is a movie. An earlier name of the file does not
    /// count, because another file can have it by then.
    /// </remarks>
    /// <param name="storedIds">Scene ids and movie keys.</param>
    /// <param name="ct">Cancels the read.</param>
    internal async Task<ILookup<string, int>> OwnersAsync(
        IReadOnlyCollection<string> storedIds, CancellationToken ct)
    {
        var rows = db.Set<DownloadedFileEntity>().Where(row => storedIds.Contains(row.RemoteId));
        var files = db.Set<VideoFile>().Where(file => file.VideoId != null);
        var byRow = rows.Join(
            files,
            row => row.FileId,
            file => file.Id,
            (row, file) => new { row.RemoteId, VideoId = file.VideoId!.Value });
        var byPath = rows
            .Where(row => !row.IsGone && !db.Set<VideoFile>().Any(file => file.Id == row.FileId))
            .Join(
                files,
                row => row.Path,
                file => file.Path,
                (row, file) => new { row.RemoteId, VideoId = file.VideoId!.Value })
            .Where(found => Movies.Any(movie => movie.Key == found.RemoteId)
                || VideoIds.Any(movie => movie == found.VideoId));
        return (await byRow
                .Union(byPath)
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .ToLookup(found => found.RemoteId, found => found.VideoId, StringComparer.Ordinal);
    }
}
