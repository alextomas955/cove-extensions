using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// The only maker of a client. The address and the key are read together for each request, so a
/// client never predates the connection it uses.
/// </summary>
internal sealed class WhisparrTargets(
    OptionsStore options,
    CredentialPort credentials,
    WhisparrTransport transport,
    MetadataSourcePort sources,
    SetupReadingHold setup,
    UnsettledSceneWrites unsettled,
    ILogger<WhisparrTargets> log)
{
    private string? _checkedAddress;

    // Held for the scope, so a pass over many files asks once.
    private (string Instance, bool TooOld)? _versionRead;

    /// <summary>
    /// States the address the setup checks of this request passed for. A client at another address
    /// then throws <see cref="ConnectionChangedException"/>, so a save made after the checks cannot
    /// send an action to a Whisparr they never read.
    /// </summary>
    public void CheckedAt(string? address) => _checkedAddress = address;

    /// <summary>The target of a request, or null where no connection is configured.</summary>
    /// <remarks>
    /// While the held setup reading says that Whisparr is unreachable, this sends nothing and reads
    /// the source as not answered. Every open page asks on load, and each request would wait out
    /// the time limit.
    /// </remarks>
    public async Task<WhisparrTarget?> ResolveAsync(CancellationToken ct)
    {
        if (await ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return null;
        }

        return await TargetAsync(
            instance,
            setup.UnreachableAt(instance.Binding.BaseAddress.ToString())
                ? new WhisparrAnswer<MetadataSource?>(WhisparrOutcome.NoAnswer, null, null)
                : await ReadSourceAsync(instance, ct).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }

    /// <summary>The target of a run whose own setup checks passed for <paramref
    /// name="checkedAddress"/>.</summary>
    /// <remarks>
    /// Reads the source whatever the held setup reading says, because a run can start seconds after
    /// that reading, with Whisparr answering again.
    /// </remarks>
    /// <exception cref="ConnectionChangedException">The stored connection names another
    /// address.</exception>
    public async Task<WhisparrTarget?> ResolveForRunAsync(string? checkedAddress, CancellationToken ct)
    {
        if (await StoredAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return null;
        }

        ThrowIfNotAt(checkedAddress, instance);
        return await TargetAsync(
            instance, await ReadSourceAsync(instance, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The target of work that no setup check comes before. Such work changes no setting and queues
    /// nothing.
    /// </summary>
    public async Task<WhisparrTarget?> ResolveConnectedAsync(CancellationToken ct)
        => await ClientAsync(ct).ConfigureAwait(false) is { } instance
            ? await TargetAsync(
                instance, await ReadSourceAsync(instance, ct).ConfigureAwait(false), ct).ConfigureAwait(false)
            : null;

    /// <summary>
    /// Null where no connection is configured, or where the connected Whisparr is too old, so the
    /// extension does nothing with it. Only the setup check and the connection test reach one that is
    /// too old, and say so.
    /// </summary>
    public async Task<WhisparrInstance?> ClientAsync(CancellationToken ct)
    {
        if (await StoredAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return null;
        }

        // The setup checks of this request read the version already.
        if (_checkedAddress is { } checkedAddress)
        {
            ThrowIfNotAt(checkedAddress, instance);
            return instance;
        }

        return setup.TooOldAt(instance.Binding.BaseAddress.ToString())
            ?? await IsTooOldAsync(instance, ct).ConfigureAwait(false)
                ? null
                : instance;
    }

    /// <summary>
    /// Whatever its version is. For a change of what Cove stores, which sends nothing, and for work that
    /// only queues a job, because the job checks the setup.
    /// </summary>
    public async Task<WhisparrInstance?> StoredAsync(CancellationToken ct)
        => await credentials.BindingAsync(ct).ConfigureAwait(false) is { } binding ? ClientFor(binding) : null;

    // False where Whisparr did not answer. The request that follows then says so.
    private async Task<bool> IsTooOldAsync(WhisparrInstance instance, CancellationToken ct)
    {
        if (_versionRead is not { } read || read.Instance != instance.Binding.Instance)
        {
            var status = (await instance.ReadStatusAsync(ct).ConfigureAwait(false)).Value;
            read = (instance.Binding.Instance, ConnectionFailureClassifier.IsTooOld(status?.Version));
            _versionRead = read;
        }

        return read.TooOld;
    }

    public WhisparrInstance ClientFor(WhisparrBinding binding) => new(binding, transport, log);

    public Task<WhisparrAnswer<MetadataSource?>> ReadSourceAsync(WhisparrInstance instance, CancellationToken ct)
        => sources.ReadAsync(instance, ct);

    /// <summary>
    /// Asks again even where Whisparr said the source cannot change. A reinstalled Whisparr answers
    /// at the same address and may read the other source.
    /// </summary>
    public Task<WhisparrAnswer<MetadataSource?>> ReadSourceAgainAsync(WhisparrInstance instance, CancellationToken ct)
    {
        sources.Forget(instance.Binding);
        return sources.ReadAsync(instance, ct);
    }

    private async Task<WhisparrTarget> TargetAsync(
        WhisparrInstance instance, WhisparrAnswer<MetadataSource?> source, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        return new WhisparrTarget(
            instance, source, WhisparrWebPage.AddressFor(stored.WhisparrWebAddress, instance.Binding))
        {
            Unsettled = unsettled,
            AreDownloadsPausedAsync = async pauseCt =>
                (await options.LoadAsync(pauseCt).ConfigureAwait(false)).Connection?.DownloadsTurnedOff is not null,
            ChosenProfile = SettingsProjector.ChosenAt(stored.Connection, instance.Binding.BaseAddress.ToString()),
        };
    }

    private static void ThrowIfNotAt(string? checkedAddress, WhisparrInstance instance)
    {
        if (!WhisparrBinding.IsSameAddress(checkedAddress, instance.Binding.BaseAddress.ToString()))
        {
            throw new ConnectionChangedException();
        }
    }
}
