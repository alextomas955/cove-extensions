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
/// and names no other scene right before the removal.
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
        return await RemoveEachAsync(target, sceneId, ran).ConfigureAwait(false);
    }

    // The user can leave the page from here on, and the downloads that are left would go on.
    private static async Task<DownloadRemovalResult> RemoveEachAsync(
        WhisparrTarget target, int sceneId, List<int> queueIds)
    {
        var removed = false;
        var why = RefusalKind.None;
        for (var at = 0; at < queueIds.Count; at++)
        {
            var (taken, refusal) = await RemoveFirstAsync(target, sceneId, queueIds[at..]).ConfigureAwait(false);
            removed |= taken;
            why = why is RefusalKind.None ? refusal : why;
            if (refusal is RefusalKind.DidNotReachWhisparr)
            {
                break;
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

    // The row is read again for each removal. Whisparr answers one only once the download client has done it, and
    // the next download can finish meanwhile.
    private static async Task<(bool Removed, RefusalKind Why)> RemoveFirstAsync(
        WhisparrTarget target, int sceneId, List<int> left)
    {
        var now = await FindAsync(target, [left[0]]).ConfigureAwait(false);
        if (now.Value is not { } rows)
        {
            return (false, Refusal.OfUnusableRead(now));
        }

        if (!rows.Any(row => row.CanBeRemoved && (row.SceneId is null || row.SceneId == sceneId)))
        {
            return (false, RefusalKind.None);
        }

        var answered = target.Counted(
            await target.Instance.RemoveFromQueueAsync(left[0], CancellationToken.None).ConfigureAwait(false));
        if (answered.Outcome is not WhisparrOutcome.NoAnswer)
        {
            return (answered.Taken, answered.NotFound ? RefusalKind.None : Refusal.OfWrite(answered));
        }

        // Whisparr can have removed the download although its answer was lost, and its own queue says so.
        // Nothing is sent twice.
        return (await FindAsync(target, left).ConfigureAwait(false)).Value is { Count: 0 }
            ? (true, RefusalKind.None)
            : (false, RefusalKind.DidNotReachWhisparr);
    }

    private static async Task<WhisparrAnswer<IReadOnlyList<QueuedDownload>>> FindAsync(
        WhisparrTarget target, IReadOnlyCollection<int> queueIds)
        => target.Counted(
            await target.Instance.FindQueuedDownloadsAsync(queueIds, CancellationToken.None).ConfigureAwait(false));

    internal static DownloadRemovalResult NothingChanged(Refusal refusal)
        => new(DownloadRemovalOutcome.NothingChanged, refusal);
}
