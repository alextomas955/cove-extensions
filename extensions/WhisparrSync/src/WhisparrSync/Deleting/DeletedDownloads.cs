using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Linking;

namespace WhisparrSync.Deleting;

/// <summary>
/// Tells Whisparr about the scenes it downloaded and whose video and files are deleted.
/// </summary>
/// <remarks>
/// A scene that Cove cannot tell about waits for a run that starts for another reason. A drive can stay
/// away for good, and every scan would then start a run that changes nothing.
/// </remarks>
internal sealed class DeletedDownloads(
    DownloadedScenePort downloads,
    VideoDetailsPort details,
    SceneFiles files,
    ArrivedFiles arrived,
    FilesLeavingTheDisk leaving,
    TimeProvider clock)
{
    // Also how many identifiers one read of Whisparr names.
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
            if (await files.ReadAsync(scene, scene.Paths, ct).ConfigureAwait(false)
                is FilePresence.Kept)
            {
                await downloads.KeepAsync(scene, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Waits first until Cove has deleted the files it means to, and answers whether one is still to be
    /// deleted. A scene that Whisparr did not change is counted.
    /// </summary>
    internal async Task<bool> TellAsync(
        LinkTarget target, DeletedScenes scenes, LinkTally tally, CancellationToken ct)
    {
        var filesStillLeaving = await leaving.AnyLeftAfterWaitAsync(ct).ConfigureAwait(false);
        var endpoint = IdentityEndpoint.StandardFor(target.Source);
        var last = string.Empty;
        while (await downloads.DeletedAfterAsync(last, ScenesInOneBatch, ct).ConfigureAwait(false) is [_, ..] batch)
        {
            last = batch[^1].RemoteId;
            await scenes.ReadAsync([.. batch.Select(scene => scene.RemoteId)], ct).ConfigureAwait(false);
            foreach (var scene in batch)
            {
                ct.ThrowIfCancellationRequested();
                var owner = await details.ResolveByRemoteIdAsync(endpoint, scene.RemoteId, ct).ConfigureAwait(false);
                if (owner.Value is { } other)
                {
                    await downloads.RecordAsync(scene.RemoteId, other, ct).ConfigureAwait(false);
                }
                else if (owner.Refusal.Kind is not RefusalKind.SeveralIdentitiesInThisNamespace && !scene.IsKept)
                {
                    await TellOfAsync(scene, scenes, tally, ct).ConfigureAwait(false);
                }
            }
        }

        return filesStillLeaving;
    }

    private async Task TellOfAsync(
        DownloadedScene scene, DeletedScenes scenes, LinkTally tally, CancellationToken ct)
    {
        var presence = await PresenceOfAsync(scene, scenes, ct).ConfigureAwait(false);
        if (presence is FilePresence.Kept)
        {
            await downloads.KeepAsync(scene, ct).ConfigureAwait(false);
        }
        else if (presence is FilePresence.Gone)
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
                tally.Add(new LinkRun { ScenesNotChanged = 1 });
            }
        }
    }

    // Whisparr can have renamed, moved or replaced the file since Cove's last scan, so its path counts as
    // one more file of the scene. In the folders for links, a file or a link stays after the library's own
    // file is deleted.
    private async Task<FilePresence> PresenceOfAsync(
        DownloadedScene scene, DeletedScenes scenes, CancellationToken ct)
    {
        var inCove = await files.ReadAsync(scene, scene.Paths, ct).ConfigureAwait(false);
        if (inCove is not FilePresence.Gone || scenes.FileInWhisparr(scene.RemoteId) is not { } reported)
        {
            return inCove;
        }

        var places = await arrived.PlacesOfAsync(reported, ct).ConfigureAwait(false);
        return places.Count == 0
            ? FilePresence.CannotTell
            : await files.ReadAsync(scene, places.Where(path => !arrived.IsInsideATree(path)), ct)
                .ConfigureAwait(false);
    }
}
