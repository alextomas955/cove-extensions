using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>What came of one search command.</summary>
internal enum SceneSearchOutcome
{
    Confirmed,

    // The instance took the command, and the read of it did not confirm it.
    Unconfirmed,
    DidNotReach,
    Declined,
    NoEntry,
}

/// <summary>A stop that came once a search command was sent, so Whisparr can have it.</summary>
internal sealed class SearchCancelledException(OperationCanceledException stopped)
    : OperationCanceledException(stopped.Message, stopped, stopped.CancellationToken);

/// <summary>Asks Whisparr to search for scenes it holds.</summary>
internal static class SceneSearch
{
    // The row decides whether the command is sent at all: a scene the instance holds no entry for
    // has no instance-side identifier for the command to name. The scene tab and a catalogue card
    // both search through here, so the two cannot come to answer one row differently.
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

    // The command is read back by its id, so a success status alone is never the evidence. One read
    // and no loop: nothing here says a release was taken. A body naming no command that can be read
    // is the instance declining, not an accepted search: nothing was named that could be asked about
    // afterwards. A success whose body is past the read limit is an accepted search instead, because
    // the limit is this product's own.
    internal static async Task<SceneSearchOutcome> SearchConfirmedAsync(
        WhisparrTarget target, IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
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
