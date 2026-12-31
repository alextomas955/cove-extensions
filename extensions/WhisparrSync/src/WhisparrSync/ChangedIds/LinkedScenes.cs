using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// A scene whose links are to the files of a video, or that a video got in place of a scene that Whisparr had
/// its file for. Once the video has another ID, only this says which scene that was.
/// </summary>
internal sealed class LinkedSceneEntity
{
    /// <summary>In the source Whisparr reads. The primary key, with the video.</summary>
    public string RemoteId { get; set; } = "";

    public int VideoId { get; set; }
}

internal static class LinkedSceneSchema
{
    public const string TableName = "whisparrsync_linked_scenes";

    /// <summary>
    /// Cove records a migration by name and skips a name it has applied. A schema change is a new
    /// migration with a new name.
    /// </summary>
    public const string Migration008Name = "008_create_whisparrsync_linked_scenes";

    /// <summary>The same string runs on Postgres and on the database the tests use.</summary>
    public const string Migration008UpSql =
        """
        CREATE TABLE IF NOT EXISTS whisparrsync_linked_scenes (
            remote_id TEXT NOT NULL,
            video_id  INTEGER NOT NULL,
            PRIMARY KEY (remote_id, video_id)
        );
        CREATE INDEX IF NOT EXISTS ix_whisparrsync_linked_scenes_video_id
            ON whisparrsync_linked_scenes (video_id);
        """;
}

internal sealed class LinkedScenePort(
    DbContext db, DownloadedMoviePort movies, SerialGate<LinkedScenePort> writes)
{
    private DbSet<LinkedSceneEntity> Rows => db.Set<LinkedSceneEntity>();

    /// <summary>Notes each of the videos that has the scene and a file now.</summary>
    internal async Task RecordAsync(
        string remoteId, MetadataSource source, IReadOnlyCollection<int> videoIds, CancellationToken ct)
    {
        if ((await NewVideosAsync(remoteId, source, videoIds, ct).ConfigureAwait(false)).Count == 0)
        {
            return;
        }

        // A sync and another job can link one scene at the same time.
        await writes.RunAsync(
            this,
            async (_, token) =>
            {
                var videos = await NewVideosAsync(remoteId, source, videoIds, token).ConfigureAwait(false);
                Rows.AddRange(videos.Select(video => new LinkedSceneEntity { RemoteId = remoteId, VideoId = video }));
                await db.SaveAndForgetAsync(token).ConfigureAwait(false);
                return true;
            },
            ct).ConfigureAwait(false);
    }

    internal Task ForgetAsync(string oldRemoteId, int videoId, CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, token) => Rows
                .Where(row => row.RemoteId == oldRemoteId && row.VideoId == videoId)
                .ExecuteDeleteAsync(token),
            ct);

    internal Task ForgetDeletedVideosAsync(CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, token) => Rows
                .Where(row => !db.Set<Video>().Any(video => video.Id == row.VideoId))
                .ExecuteDeleteAsync(token),
            ct);

    // By the video, because Cove indexes identifiers by video alone and this runs once for each scene.
    private async Task<IReadOnlyList<int>> NewVideosAsync(
        string remoteId, MetadataSource source, IReadOnlyCollection<int> videoIds, CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var carried = await movies.SceneIdentities
            .Where(row => videoIds.Contains(row.VideoId)
                && row.RemoteId == remoteId
                && db.Set<VideoFile>().Any(file => file.VideoId == row.VideoId)
                && !Rows.Any(noted => noted.RemoteId == remoteId && noted.VideoId == row.VideoId))
            .Select(row => new { row.VideoId, row.Endpoint })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Cove's same-source rule cannot be translated into a query, so it is applied in memory.
        return [.. carried
            .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, namespaced))
            .Select(row => row.VideoId)
            .Distinct()];
    }
}
