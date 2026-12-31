using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>A stop that came once a search command was sent, so Whisparr can have it.</summary>
internal sealed class SearchCancelledException(OperationCanceledException stopped)
    : OperationCanceledException(stopped.Message, stopped, stopped.CancellationToken);

internal static class SceneSearch
{
    // A scene Whisparr holds no entry for has no id for the command to name, so nothing is sent.
    internal static async Task<RefusalKind> SearchRowAsync(
        SceneOnInstance row, WhisparrTarget target, CancellationToken ct)
    {
        if (row.State == WhisparrEntityState.NotAdded)
        {
            return RefusalKind.WhisparrHasNoEntryForScene;
        }

        return row.InstanceId is { } sceneId
            ? await SearchAsync(target, [sceneId], ct).ConfigureAwait(false)
            : RefusalKind.InstanceRefused;
    }

    internal static async Task<RefusalKind> SearchAsync(
        WhisparrTarget target, IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        if (await target.AreDownloadsPausedAsync(ct).ConfigureAwait(false))
        {
            return RefusalKind.DownloadsPaused;
        }

        ct.ThrowIfCancellationRequested();
        try
        {
            return Refusal.OfWrite(target.Counted(
                await target.Instance.SearchScenesAsync(sceneIds, ct).ConfigureAwait(false)));
        }
        catch (OperationCanceledException stopped) when (ct.IsCancellationRequested)
        {
            throw new SearchCancelledException(stopped);
        }
    }
}
