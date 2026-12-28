using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Deleting;

/// <summary>
/// Tells Whisparr about the scenes whose files were deleted, as the user's setting says. Held for
/// one run.
/// </summary>
internal sealed class DeletedScenes(WhisparrTarget target, DeletedFileBehavior behavior, LinkTally tally)
{
    // Whisparr's rows for the scenes last asked about. Null once a request got no answer: nothing
    // more is asked in this run, and the links stay for the next one.
    private IReadOnlyDictionary<string, WhisparrHeldCard>? _held =
        new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);

    internal async Task ReadAsync(IReadOnlyList<string> remoteIds, CancellationToken ct)
    {
        if (behavior is not DeletedFileBehavior.KeepMonitored && _held is not null)
        {
            _held = await SceneReader.ReadHeldAsync(remoteIds, target, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Null where Whisparr has no file for the scene, was not read, or is not to be told.
    /// </summary>
    internal string? FileInWhisparr(string remoteId) => _held?.GetValueOrDefault(remoteId)?.FilePath;

    /// <summary>
    /// Whether the links of the scene may go: Whisparr took the change, needs none, or is not to be
    /// told.
    /// </summary>
    internal async Task<bool> TellAsync(string remoteId, CancellationToken ct)
    {
        if (behavior is DeletedFileBehavior.KeepMonitored)
        {
            return true;
        }

        if (_held is null)
        {
            return false;
        }

        if (!_held.TryGetValue(remoteId, out var card))
        {
            return true;
        }

        var scene = new SceneVerbTarget(target, remoteId);
        var excludes = behavior is DeletedFileBehavior.Exclude;
        if (!excludes && card.State is WhisparrEntityState.Unmonitored)
        {
            scene.KeepAs(card.InstanceId, monitored: false);
            return true;
        }

        var told = (await (excludes
            ? scene.ExcludeAsync(card, title: null, ct)
            : scene.SetMonitoredAsync(card.InstanceId, monitored: false, ct)).ConfigureAwait(false)).Kind;
        if (told is RefusalKind.None)
        {
            tally.Add(excludes ? new LinkRun { ScenesExcluded = 1 } : new LinkRun { ScenesUnmonitored = 1 });
        }
        else if (told is RefusalKind.DidNotReachWhisparr)
        {
            _held = null;
        }

        return told is RefusalKind.None or RefusalKind.SceneIsAlreadyExcluded;
    }
}
