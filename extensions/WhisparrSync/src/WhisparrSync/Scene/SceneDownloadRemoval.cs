using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>
/// Takes the running downloads of one scene away. A finished download is never removed, because its file
/// can be the only copy the user has.
/// </summary>
/// <remarks>
/// A download is removed only where its row named the scene before the unmonitor, and where the row still runs
/// and names no other scene after it.
/// </remarks>
internal static class SceneDownloadRemoval
{
    /// <param name="reached">Whether the account that asked reaches the scene of this row. Null where that
    /// was decided before.</param>
    internal static async Task<DownloadRemovalResult> RunAsync(
        SceneVerbTarget scene, Func<SceneOnInstance, bool>? reached, CancellationToken ct)
    {
        var target = scene.Target;
        var begunBefore = target.Unsettled.Begun;
        if (await scene.ReadRowAsync(ct).ConfigureAwait(false) is not { } row)
        {
            return NothingChanged(RefusalKind.DidNotReachWhisparr);
        }

        if (row.InstanceId is not { } sceneId)
        {
            return NothingChanged(row.State is WhisparrEntityState.NotAdded
                ? RefusalKind.WhisparrHasNoEntryForScene
                : RefusalKind.InstanceRefused);
        }

        if (reached?.Invoke(row) is false)
        {
            return NothingChanged(RefusalKind.CallerMayNotReachThisEntity);
        }

        // Read before the unmonitor. That change makes Whisparr look for the scene of the download again, by
        // its title alone, and the row can then name no scene. Its id stays.
        var before = target.Counted(
            await target.Instance.ReadQueuedDownloadsOfAsync(sceneId, ct).ConfigureAwait(false));
        if (before.Value is not { } seen)
        {
            return NothingChanged(Refusal.OfUnusableRead(before));
        }

        // Unmonitored first, because Whisparr can download a monitored scene again at once.
        if (row.State is WhisparrEntityState.Unmonitored)
        {
            scene.KeepAs(sceneId, monitored: false, begunBefore);
        }
        else if (await scene.SetMonitoredAsync(sceneId, monitored: false, followsImport: true, ct)
                .ConfigureAwait(false) is var refusal and not { Kind: RefusalKind.None })
        {
            return NothingChanged(refusal);
        }

        List<int> ran = [.. seen.Where(row => row.CanBeRemoved).Select(row => row.QueueId)];
        return await RemoveAsync(target, sceneId, ran).ConfigureAwait(false);
    }

    // The user can leave the page from here on, and the downloads that are left would go on.
    private static async Task<DownloadRemovalResult> RemoveAsync(
        WhisparrTarget target, int sceneId, List<int> ran)
    {
        if (ran.Count == 0)
        {
            return new(DownloadRemovalOutcome.NoDownloadFound, RefusalKind.None);
        }

        var after = await FindAsync(target, ran).ConfigureAwait(false);
        if (after.Value is not { } rows)
        {
            return new(DownloadRemovalOutcome.NotRemoved, Refusal.OfUnusableRead(after));
        }

        var stillRun = rows.Where(row => row.CanBeRemoved && (row.SceneId is null || row.SceneId == sceneId));
        return await RemoveEachAsync(target, [.. stillRun.Select(row => row.QueueId)]).ConfigureAwait(false);
    }

    private static async Task<DownloadRemovalResult> RemoveEachAsync(WhisparrTarget target, List<int> queueIds)
    {
        var removed = false;
        var why = RefusalKind.None;
        for (var at = 0; at < queueIds.Count; at++)
        {
            var answered = target.Counted(
                await target.Instance.RemoveFromQueueAsync(queueIds[at], CancellationToken.None).ConfigureAwait(false));
            if (answered.Outcome is WhisparrOutcome.NoAnswer)
            {
                // Whisparr can have removed the download although its answer was lost, and its own queue says
                // so. Nothing is sent twice.
                if ((await FindAsync(target, queueIds[at..]).ConfigureAwait(false)).Value is { Count: 0 })
                {
                    removed = true;
                }
                else if (why is RefusalKind.None)
                {
                    why = RefusalKind.DidNotReachWhisparr;
                }

                break;
            }

            removed |= answered.Taken;
            if (why is RefusalKind.None && !answered.NotFound)
            {
                why = Refusal.OfWrite(answered);
            }
        }

        var outcome = (why, removed) switch
        {
            (not RefusalKind.None, _) => DownloadRemovalOutcome.NotRemoved,
            (_, true) => DownloadRemovalOutcome.Removed,
            _ => DownloadRemovalOutcome.NoDownloadFound,
        };
        return new(outcome, why);
    }

    private static async Task<WhisparrAnswer<IReadOnlyList<QueuedDownload>>> FindAsync(
        WhisparrTarget target, IReadOnlyCollection<int> queueIds)
        => target.Counted(
            await target.Instance.FindQueuedDownloadsAsync(queueIds, CancellationToken.None).ConfigureAwait(false));

    internal static DownloadRemovalResult NothingChanged(Refusal refusal)
        => new(DownloadRemovalOutcome.NothingChanged, refusal);
}
