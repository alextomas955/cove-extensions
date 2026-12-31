using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

internal enum SceneSearchOutcome
{
    Confirmed,

    // Whisparr took the command, and the read of it did not confirm it.
    Unconfirmed,
    DidNotReach,
    Declined,
    NoEntry,

    // Nothing was sent.
    DownloadsPaused,
}

/// <summary>A stop that came once a search command was sent, so Whisparr can have it.</summary>
internal sealed class SearchCancelledException(OperationCanceledException stopped)
    : OperationCanceledException(stopped.Message, stopped, stopped.CancellationToken);

internal static class SceneSearch
{
    // A scene Whisparr holds no entry for has no id for the command to name, so nothing is sent.
    internal static async Task<SceneSearchOutcome> SearchRowAsync(
        SceneOnInstance row, WhisparrTarget target, CancellationToken ct)
    {
        if (row.State == WhisparrEntityState.NotAdded)
        {
            return SceneSearchOutcome.NoEntry;
        }

        return row.InstanceId is { } sceneId
            ? await SearchConfirmedAsync(target, [sceneId], ct).ConfigureAwait(false)
            : SceneSearchOutcome.Declined;
    }

    // The command is read back once by its id, because a success status alone is no evidence. A
    // body naming no command is Whisparr declining. A success whose body is past the read limit is
    // an accepted search, because the limit is this extension's own.
    internal static async Task<SceneSearchOutcome> SearchConfirmedAsync(
        WhisparrTarget target, IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        if (await target.AreDownloadsPausedAsync(ct).ConfigureAwait(false))
        {
            return SceneSearchOutcome.DownloadsPaused;
        }

        ct.ThrowIfCancellationRequested();
        try
        {
            return await SendAsync(target, sceneIds, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException stopped) when (ct.IsCancellationRequested)
        {
            throw new SearchCancelledException(stopped);
        }
    }

    private static async Task<SceneSearchOutcome> SendAsync(
        WhisparrTarget target, IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        var posted = target.Counted(
            await target.Instance.SearchScenesAsync(sceneIds, ct).ConfigureAwait(false));
        if (posted.Value is { } commandId)
        {
            var readBack = target.Counted(
                await target.Instance.ReadCommandAsync(commandId, ct).ConfigureAwait(false));
            return readBack.Value == commandId ? SceneSearchOutcome.Confirmed : SceneSearchOutcome.Unconfirmed;
        }

        return posted switch
        {
            { Outcome: WhisparrOutcome.NoAnswer } => SceneSearchOutcome.DidNotReach,
            { Outcome: WhisparrOutcome.TooLarge, Taken: true } => SceneSearchOutcome.Unconfirmed,
            _ => SceneSearchOutcome.Declined,
        };
    }
}
