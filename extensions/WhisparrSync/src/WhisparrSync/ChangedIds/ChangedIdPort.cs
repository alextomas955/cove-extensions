using System.Runtime.CompilerServices;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Paths;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// A video that Whisparr is to be told of. <c>RemoteId</c> is the ID that it has now, and
/// <c>OldRemoteIds</c> are those of the other scenes that Whisparr has its file for. <c>MovedPaths</c> is
/// where its files are that were renamed or moved in Cove.
/// </summary>
internal sealed record ChangedId(
    int VideoId, string RemoteId, IReadOnlyList<string> OldRemoteIds, IReadOnlyList<string> MovedPaths);

/// <summary>
/// The videos whose ID, or whose file's place or name, changed after Whisparr got the file. Read from what was
/// noted then, so it does not matter how the ID changed or how long ago. A movie is left out: its file is
/// not the file of a scene, whatever ID its video has.
/// </summary>
internal sealed class ChangedIdPort(
    DbContext db,
    EntityIdentityPort identities,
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
            var noted = (await Changed(videoId)
                    .Where(row => videos.Contains(row.VideoId))
                    .Select(row => new { row.VideoId, row.RemoteId, row.Path, row.ToTell })
                    .ToListAsync(ct)
                    .ConfigureAwait(false))
                .ToLookup(row => row.VideoId);
            foreach (var (id, remoteId) in await identities.ResolveScenesAsync(videos, source, ct)
                .ConfigureAwait(false))
            {
                // One scene can be spelled in two cases.
                string[] old = [.. noted[id]
                    .Select(row => row.RemoteId)
                    .Where(one => !string.Equals(one, remoteId, StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.Ordinal)];
                string[] moved = [.. noted[id].Where(row => row.ToTell).Select(row => row.Path)];
                if (old.Length + moved.Length > 0)
                {
                    yield return new ChangedId(id, remoteId, old, moved);
                }
            }
        }
    }

    /// <summary>
    /// Those of the videos whose file Whisparr can still have for a scene that the video had before.
    /// </summary>
    internal async Task<IReadOnlySet<int>> WithAnOldSceneAsync(
        IReadOnlyList<int> videoIds, string remoteId, CancellationToken ct)
    {
        var noted = await Changed(videoId: null)
            .Where(row => videoIds.Contains(row.VideoId)
                && !db.Set<VideoRemoteId>().Any(id => id.VideoId == row.VideoId && id.RemoteId == row.RemoteId))
            .Select(row => new { row.VideoId, row.RemoteId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // One scene can be spelled in two cases.
        return noted
            .Where(row => !string.Equals(row.RemoteId, remoteId, StringComparison.OrdinalIgnoreCase))
            .Select(row => row.VideoId)
            .ToHashSet();
    }

    /// <summary>Whether the video still has the ID that was read. The user can change it again while a run
    /// works.</summary>
    internal Task<bool> IsCurrentAsync(ChangedId video, CancellationToken ct)
        => db.Set<VideoRemoteId>().AnyAsync(id => id.VideoId == video.VideoId && id.RemoteId == video.RemoteId, ct);

    /// <summary>The files that are on disk now, of the video and of every other video with that ID.</summary>
    internal async Task<IReadOnlySet<string>> OnDiskAsync(int videoId, string remoteId, CancellationToken ct)
        => (await db.Set<VideoFile>()
                .Where(file => file.VideoId == videoId
                    || db.Set<VideoRemoteId>().Any(id => id.VideoId == file.VideoId && id.RemoteId == remoteId))
                .Select(file => file.Path)
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .Where(path => FilePathPort.IsThere(path) is true)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Notes that the video's file belongs to the new scene and no more to the old ones, and that Whisparr was
    /// told where it is. When the video is deleted, Whisparr is told of the new scene from now on.
    /// </summary>
    // The new scene is noted also where Whisparr does not have it, so that a scene added later is known.
    internal async Task FinishAsync(ChangedId video, CancellationToken ct)
    {
        await MoveNotesAsync(video, isStillToTell: false, ct).ConfigureAwait(false);
        await downloads.ToldAsync(video.VideoId, video.MovedPaths, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Notes that the old scenes gave up the video's file, and that Whisparr is still to be told of the new one.
    /// </summary>
    internal Task LeaveOldScenesAsync(ChangedId video, CancellationToken ct)
        => MoveNotesAsync(video, isStillToTell: true, ct);

    private async Task MoveNotesAsync(ChangedId video, bool isStillToTell, CancellationToken ct)
    {
        foreach (var old in video.OldRemoteIds)
        {
            await downloads.MoveAsync(old, video.RemoteId, video.VideoId, isStillToTell, ct).ConfigureAwait(false);
        }
    }

    // A video without a file has nothing to move, and one without an ID says no other scene.
    private IQueryable<DownloadedFileEntity> Changed(int? videoId)
    {
        var noted = db.Set<DownloadedFileEntity>().AsNoTracking();
        return (videoId is { } one ? noted.Where(row => row.VideoId == one) : noted)
            .Where(row => db.Set<VideoRemoteId>().Any(id => id.VideoId == row.VideoId)
                && (row.ToTell
                    || !db.Set<VideoRemoteId>().Any(id => id.VideoId == row.VideoId && id.RemoteId == row.RemoteId))
                && db.Set<VideoFile>().Any(file => file.VideoId == row.VideoId)
                && !movies.VideoIds.Any(movie => movie == row.VideoId));
    }
}
