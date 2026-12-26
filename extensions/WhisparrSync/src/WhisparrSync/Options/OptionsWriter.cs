using WhisparrSync.Connection;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Options;

/// <summary>Reads the stored options and changes them under the gate every writer shares.</summary>
internal sealed class OptionsWriter(OptionsStore store, OptionsWriteGate gate, CredentialPort credentials)
{
    public Task<WhisparrSyncOptions> LoadAsync(CancellationToken ct) => store.LoadAsync(ct);

    /// <inheritdoc cref="OptionsWriteGate.MutateAsync"/>
    public Task<WhisparrSyncOptions> MutateAsync(
        Func<WhisparrSyncOptions, WhisparrSyncOptions> fold, CancellationToken ct)
        => gate.MutateAsync(store, fold, ct);

    /// <inheritdoc cref="OptionsWriteGate.MutateAfterAsync"/>
    public Task<WhisparrSyncOptions> MutateAfterAsync(
        Func<WhisparrSyncOptions, CancellationToken, Task> write,
        Func<WhisparrSyncOptions, WhisparrSyncOptions> fold,
        bool replaceUnreadable,
        CancellationToken ct)
        => gate.MutateAfterAsync(store, write, fold, replaceUnreadable, ct);

    /// <summary>
    /// Applies <paramref name="fold"/>, and tells it whether the stored connection still names
    /// <paramref name="probedAddress"/>.
    /// </summary>
    /// <remarks>
    /// The address is read under the gate. A save made while the caller's request was in flight may
    /// have moved it, and a reading taken at the old address then describes an instance the row no
    /// longer names.
    /// </remarks>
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
}
