using WhisparrSync.Contracts;

using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Connection;

/// <summary>Waits while Whisparr reads the scene list of one studio or performer.</summary>
internal sealed class CatalogueReadWait(TimeProvider clock)
{
    // How often Whisparr's command list is read.
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    /// <summary>
    /// False where the command list could not be read <paramref name="unreadInARow"/> times in a
    /// row, so nothing says that the read is over.
    /// </summary>
    internal async Task<bool> EndedAsync(
        WhisparrEntityKind kind,
        int entityId,
        WhisparrTarget target,
        int unreadInARow,
        IJobProgress progress,
        CancellationToken ct)
    {
        var unread = 0;
        while (true)
        {
            var pending = (await target.Instance.IsCatalogueReadPendingAsync(kind, entityId, ct)
                .ConfigureAwait(false)).Value;
            if (pending is false)
            {
                return true;
            }

            unread = pending is null ? unread + 1 : 0;
            if (unread == unreadInARow)
            {
                return false;
            }

            progress.Report(0d, WaitingSentence(kind));
            await Task.Delay(Poll, clock, ct).ConfigureAwait(false);
        }
    }

    private static string WaitingSentence(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Performer
            ? "Waiting for Whisparr to finish reading this performer's scene list."
            : "Waiting for Whisparr to finish reading this studio's scene list.";
}
