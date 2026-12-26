using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>The stored options and the stored connection they describe, injected together.</summary>
internal sealed record ConnectionWriting(OptionsWriting Options, CredentialPort Credentials)
{
    /// <summary>
    /// Applies <paramref name="fold"/> to the stored options, telling it whether the stored connection
    /// still names <paramref name="probedAddress"/>.
    /// </summary>
    /// <remarks>
    /// The address is read under the gate rather than before it. A save committed while the caller's
    /// request was in flight may have moved it, and what the request learned then describes an instance
    /// the row no longer names.
    /// </remarks>
    public Task<WhisparrSyncOptions> FoldCheckingAddressAsync(
        string? probedAddress, Func<WhisparrSyncOptions, bool, WhisparrSyncOptions> fold, CancellationToken ct)
    {
        var stillThere = false;
        return Options.Gate.MutateAfterAsync(
            Options.Store,
            async (_, readCt) =>
            {
                var held = await Credentials.ReadConnectionAsync(readCt).ConfigureAwait(false);
                stillThere = WhisparrBinding.IsSameAddress(held?.Address, probedAddress);
            },
            stored => fold(stored, stillThere),
            ct);
    }
}
