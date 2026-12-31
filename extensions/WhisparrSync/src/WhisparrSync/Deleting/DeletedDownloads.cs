using System.Globalization;
using Cove.Core.Common;
using WhisparrSync.ChangedIds;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Deleting;

/// <summary>
/// Tells Whisparr about the scenes and movies that it has a file for and whose video and files are deleted.
/// </summary>
/// <remarks>
/// A scene that Cove cannot tell about waits for a run that starts for another reason. A drive can stay
/// away for good, and every scan would then start a run that changes nothing.
/// </remarks>
internal sealed class DeletedDownloads(
    DownloadedScenePort downloads,
    DownloadedMoviePort movies,
    OwnedScenePort library,
    SceneFiles files,
    ArrivedFiles arrived,
    ChangedIdsState changedIds,
    TimeProvider clock)
{
    // Also how many identifiers one read of the library and one of Whisparr name.
    private const int ScenesInOneBatch = 100;

    /// <summary>
    /// Notes that each scene of the video was deleted, and whether the user kept its file. The file still
    /// has the name that Cove knows. Cove lists the files it means to delete before it reports the video
    /// as deleted.
    /// </summary>
    internal async Task VideoDeletedAsync(int videoId, CancellationToken ct)
    {
        foreach (var scene in await downloads.LeftByAsync(videoId, ct).ConfigureAwait(false))
        {
            await downloads.NoteDeletedAsync(scene.RemoteId, clock.GetUtcNow(), keepsEarlier: false, ct)
                .ConfigureAwait(false);
            if (await ReadAsync(scene, scene.Paths, ct).ConfigureAwait(false)
                is FilePresence.Kept)
            {
                await downloads.KeepAsync(scene, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Tells Whisparr of each scene. One that Whisparr did not change is counted.</summary>
    internal async Task TellAsync(
        LinkTarget target, DeletedScenes scenes, LinkTally tally, IJobProgress progress, CancellationToken ct)
    {
        var endpoint = IdentityEndpoint.StandardFor(target.Source);
        var total = await downloads.CountDeletedAsync(ct).ConfigureAwait(false);
        var reached = 0;
        var last = string.Empty;
        while (await downloads.DeletedAfterAsync(last, ScenesInOneBatch, ct).ConfigureAwait(false) is [_, ..] batch)
        {
            last = batch[^1].RemoteId;
            string[] named = [.. batch.Select(scene => scene.RemoteId)];
            await scenes.ReadAsync(named, ct).ConfigureAwait(false);
            var owners = await library
                .ReadOwnersAsync(endpoint, [.. named.Where(id => !MovieKey.Is(id))], ct).ConfigureAwait(false);
            var fileOwners = await movies.OwnersAsync(named, ct).ConfigureAwait(false);
            foreach (var scene in batch)
            {
                ct.ThrowIfCancellationRequested();
                var isMovie = MovieKey.Is(scene.RemoteId);

                // A video deleted during the run adds one.
                total = Math.Max(total, ++reached);
                progress.Report(
                    (double)(reached - 1) / total,
                    string.Create(CultureInfo.InvariantCulture, $"Deleted {(isMovie ? "movie" : "scene")} {reached:N0} of {total:N0}"));

                // The file goes first. The video that a merge kept can have another ID, and Whisparr still has
                // that file for this scene.
                int[] videos = [.. (fileOwners.Contains(scene.RemoteId) ? fileOwners : owners)[scene.RemoteId]];
                if (videos is [var other])
                {
                    await downloads.TakeOverAsync(scene.RemoteId, other, ct).ConfigureAwait(false);
                    changedIds.WaitForWhisparr();
                }
                else if (videos.Length == 0 && !scene.IsKept)
                {
                    await TellOfAsync(target.Whisparr.Instance, scene, scenes, tally, ct).ConfigureAwait(false);
                }
            }
        }

        await downloads.ForgetKeptAsync(ct).ConfigureAwait(false);
    }

    private async Task TellOfAsync(
        WhisparrInstance instance, DownloadedScene scene, DeletedScenes scenes, LinkTally tally, CancellationToken ct)
    {
        var presence = await PresenceOfAsync(instance, scene, scenes, ct).ConfigureAwait(false);
        if (presence is FilePresence.Kept)
        {
            await downloads.KeepAsync(scene, ct).ConfigureAwait(false);
        }
        else if (presence is FilePresence.Gone && await downloads.IsUntouchedAsync(scene, ct).ConfigureAwait(false))
        {
            // Cove reports the videos of one delete side by side, so this can be the first to see the scene.
            // It can also run long after the delete, and Whisparr can have downloaded the scene again since.
            await downloads.NoteDeletedAsync(scene.RemoteId, clock.GetUtcNow(), keepsEarlier: true, ct)
                .ConfigureAwait(false);
            if (await scenes.TellAsync(scene.RemoteId, ct).ConfigureAwait(false))
            {
                await downloads.ForgetAsync(scene, ct).ConfigureAwait(false);
            }
            else
            {
                tally.Add(MovieKey.Is(scene.RemoteId)
                    ? new LinkRun { MoviesNotChanged = 1 }
                    : new LinkRun { ScenesNotChanged = 1 });
            }
        }
    }

    // Whisparr can have renamed, moved or replaced the file since Cove's last scan, so its path counts as one
    // more file of the scene. Whisparr itself also finds no file where the drive is not connected, so it is
    // not asked.
    private async Task<FilePresence> PresenceOfAsync(
        WhisparrInstance instance, DownloadedScene scene, DeletedScenes scenes, CancellationToken ct)
    {
        var inCove = await ReadAsync(scene, scene.Paths, ct).ConfigureAwait(false);
        if (inCove is not FilePresence.Gone || scenes.FileInWhisparr(scene.RemoteId) is not { } reported)
        {
            return inCove;
        }

        var places = await arrived.PlacesOfAsync(instance, reported, ct).ConfigureAwait(false);
        return places.Count == 0
            ? FilePresence.CannotTell
            : await ReadAsync(scene, places, ct).ConfigureAwait(false);
    }

    // Renamer can give a file the name that a file of this scene had before. That one is not a file of the
    // scene that stayed.
    private async Task<FilePresence> ReadAsync(
        DownloadedScene scene, IEnumerable<string> paths, CancellationToken ct)
    {
        var reused = await downloads.NamesReusedAsync(scene, ct).ConfigureAwait(false);
        return await files.ReadAsync(scene, paths.Except(reused, FilesystemPaths.PathComparer), ct)
            .ConfigureAwait(false);
    }
}
