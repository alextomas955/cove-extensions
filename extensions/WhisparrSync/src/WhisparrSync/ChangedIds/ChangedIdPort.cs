using System.Runtime.CompilerServices;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// A video with another ID than the scenes that Whisparr got its file for. <c>RemoteId</c> is the ID that
/// the video has now.
/// </summary>
internal sealed record ChangedId(int VideoId, string RemoteId, IReadOnlyList<string> OldRemoteIds);

/// <summary>
/// The videos whose ID changed after Whisparr downloaded their file or Cove linked it. Read from what was
/// noted then, so it does not matter how the ID changed or how long ago. A movie is left out: its file is
/// not the file of a scene, whatever ID its video has.
/// </summary>
internal sealed class ChangedIdPort(
    DbContext db,
    EntityIdentityPort identities,
    LinkedScenePort linked,
    DownloadedScenePort downloads,
    DownloadedMoviePort movies)
{
    private const int VideosInOnePage = 100;

    /// <summary>
    /// One short query without the source, which only Whisparr says. So this can also be true for a video
    /// whose only other ID is from another source. <see cref="ReadAsync"/> leaves that one out.
    /// </summary>
    /// <param name="videoId">Null for every video.</param>
    internal Task<bool> AnyAsync(int? videoId, CancellationToken ct) => Changed(videoId).AnyAsync(ct);

    /// <summary>
    /// Leaves out a video with no single ID of the source, because nothing says which scene it is now.
    /// </summary>
    internal async IAsyncEnumerable<ChangedId> ReadAsync(
        MetadataSource source, int? videoId, [EnumeratorCancellation] CancellationToken ct)
    {
        var after = 0;
        while (true)
        {
            var last = after;
            var videos = await Changed(videoId)
                .Where(row => row.VideoId > last)
                .Select(row => row.VideoId)
                .Distinct()
                .OrderBy(id => id)
                .Take(VideosInOnePage)
                .ToListAsync(ct)
                .ConfigureAwait(false);
            if (videos.Count == 0)
            {
                yield break;
            }

            after = videos[^1];
            var old = (await Changed(videoId)
                    .Where(row => videos.Contains(row.VideoId))
                    .Distinct()
                    .ToListAsync(ct)
                    .ConfigureAwait(false))
                .ToLookup(row => row.VideoId, row => row.RemoteId);
            foreach (var (id, remoteId) in await identities.ResolveScenesAsync(videos, source, ct)
                .ConfigureAwait(false))
            {
                // One scene can be spelled in two cases.
                string[] left = [.. old[id]
                    .Where(one => !string.Equals(one, remoteId, StringComparison.OrdinalIgnoreCase))];
                if (left.Length > 0)
                {
                    yield return new ChangedId(id, remoteId, left);
                }
            }
        }
    }

    /// <summary>Whether the video still has the ID that was read. The user can change it again while a run
    /// works.</summary>
    internal Task<bool> IsCurrentAsync(ChangedId video, CancellationToken ct)
        => db.Set<VideoRemoteId>().AnyAsync(id => id.VideoId == video.VideoId && id.RemoteId == video.RemoteId, ct);

    /// <summary>
    /// Whether the files of the video were linked for the ID that was read. It is noted at the link, so it is
    /// false where the video got the ID only after that.
    /// </summary>
    internal Task<bool> IsLinkedAsync(ChangedId video, CancellationToken ct)
        => db.Set<LinkedSceneEntity>()
            .AnyAsync(row => row.VideoId == video.VideoId && row.RemoteId == video.RemoteId, ct);

    /// <summary>
    /// Notes that the video's file belongs to the new scene and no more to the old one. When the video is
    /// deleted, Whisparr is told of the new scene from now on.
    /// </summary>
    // The new scene is noted also where Whisparr does not have it, because its file can be in the folder that
    // Whisparr uses for the old scene.
    internal async Task FinishAsync(
        ChangedId video, string oldRemoteId, MetadataSource source, CancellationToken ct)
    {
        await linked.RecordAsync(video.RemoteId, source, [video.VideoId], ct).ConfigureAwait(false);
        await downloads.MoveAsync(oldRemoteId, video.RemoteId, video.VideoId, ct).ConfigureAwait(false);
        await linked.ForgetAsync(oldRemoteId, video.VideoId, ct).ConfigureAwait(false);
    }

    internal Task ForgetDeletedVideosAsync(CancellationToken ct) => linked.ForgetDeletedVideosAsync(ct);

    // A video without a file has nothing to move, and one without an ID says no other scene.
    private IQueryable<SceneOfVideo> Changed(int? videoId)
    {
        var noted = db.Set<DownloadedFileEntity>()
            .Select(row => new SceneOfVideo { RemoteId = row.RemoteId, VideoId = row.VideoId })
            .Concat(db.Set<LinkedSceneEntity>()
                .Select(row => new SceneOfVideo { RemoteId = row.RemoteId, VideoId = row.VideoId }));
        return (videoId is { } one ? noted.Where(row => row.VideoId == one) : noted)
            .Where(row => db.Set<VideoRemoteId>().Any(id => id.VideoId == row.VideoId)
                && !db.Set<VideoRemoteId>().Any(id => id.VideoId == row.VideoId && id.RemoteId == row.RemoteId)
                && db.Set<VideoFile>().Any(file => file.VideoId == row.VideoId)
                && !movies.VideoIds.Any(movie => movie == row.VideoId));
    }

    private sealed class SceneOfVideo
    {
        public string RemoteId { get; init; } = "";

        public int VideoId { get; init; }
    }
}
