using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Reads the stored options, and runs every change to them one at a time.</summary>
/// <remarks>
/// Cove's store has no row version and no concurrency check, so two writers that each load the
/// blob, change one member and save it all lose one another's change with no error. The gate is
/// therefore held across the load, the fold and the save. The fold is synchronous, so no request is
/// awaited under the gate.
/// </remarks>
internal sealed class OptionsWriter(
    OptionsStore store,
    SerialGate<OptionsWriter> gate,
    CredentialPort credentials,
    ILogger<OptionsWriter> log)
{
    public Task<WhisparrSyncOptions> LoadAsync(CancellationToken ct) => store.LoadAsync(ct);

    /// <summary>
    /// Applies <paramref name="fold"/> to the options as this call loads them, and answers what is
    /// stored after it.
    /// </summary>
    /// <remarks>
    /// Nothing is written when the fold changes nothing, nor over a stored blob the model could not
    /// bind. The fold then ran on the defaults, and saving them would replace the stored connection
    /// and everything beside it. Such a call answers the defaults and does not throw.
    /// </remarks>
    public Task<WhisparrSyncOptions> MutateAsync(
        Func<WhisparrSyncOptions, WhisparrSyncOptions> fold, CancellationToken ct)
        => MutateAfterAsync(null, fold, replaceUnreadable: false, ct);

    /// <summary>
    /// Runs <paramref name="write"/> against a store beside the options, such as the credential
    /// row, and then applies <paramref name="fold"/>, under one hold.
    /// </summary>
    /// <remarks>
    /// <paramref name="write"/> must send no request, because every other writer of the blob waits
    /// behind it. It is not undone when the fold declines to save.
    /// <para>
    /// <paramref name="replaceUnreadable"/> saves over a blob the model could not bind, for the
    /// user's own save. That save is the only way out of such a blob, so it is written even when it
    /// equals the defaults.
    /// </para>
    /// </remarks>
    public Task<WhisparrSyncOptions> MutateAfterAsync(
        Func<WhisparrSyncOptions, CancellationToken, Task>? write,
        Func<WhisparrSyncOptions, WhisparrSyncOptions> fold,
        bool replaceUnreadable,
        CancellationToken ct)
        => gate.RunAsync(
            this, (writer, token) => writer.MutateAloneAsync(write, fold, replaceUnreadable, token), ct);

    /// <summary>
    /// Applies <paramref name="fold"/>, and tells it whether the stored connection still names
    /// <paramref name="probedAddress"/>. A save during the caller's request may have moved it, and
    /// the caller's reading is then of another Whisparr.
    /// </summary>
    public Task<WhisparrSyncOptions> MutateCheckingAddressAsync(
        string? probedAddress,
        Func<WhisparrSyncOptions, bool, WhisparrSyncOptions> fold,
        CancellationToken ct)
    {
        var stillThere = false;
        return MutateAfterAsync(
            async (_, readCt) =>
            {
                var held = await credentials.ReadConnectionAsync(readCt).ConfigureAwait(false);
                stillThere = WhisparrBinding.IsSameAddress(held?.Address, probedAddress);
            },
            stored => fold(stored, stillThere),
            replaceUnreadable: false,
            ct);
    }

    private async Task<WhisparrSyncOptions> MutateAloneAsync(
        Func<WhisparrSyncOptions, CancellationToken, Task>? write,
        Func<WhisparrSyncOptions, WhisparrSyncOptions> fold,
        bool replaceUnreadable,
        CancellationToken ct)
    {
        var load = await store.LoadReportedAsync(ct).ConfigureAwait(false);
        var stored = load.Options;

        if (write is not null)
        {
            await write(stored, ct).ConfigureAwait(false);
        }

        var next = fold(stored);

        // Compared as stored, so a member that is not stored cannot make a write vanish.
        var replacing = !load.Bound && replaceUnreadable;
        if (!replacing && string.Equals(
                WhisparrSyncOptions.Persisted(next),
                WhisparrSyncOptions.Persisted(stored),
                StringComparison.Ordinal))
        {
            return stored;
        }

        if (!load.Bound && !replacing)
        {
            // After the equal-value test, so a fold that would have written nothing is not reported
            // as a refusal.
            WhisparrSyncLog.OptionsMutationRefusedOverUnreadableBlob(log);
            return stored;
        }

        await store.SaveAsync(next, ct).ConfigureAwait(false);
        return next;
    }
}
