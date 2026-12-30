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
                : await ReadSourceOfSupportedAsync(instance, askVersionAgain: false, ct).ConfigureAwait(false),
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
        if (await ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return null;
        }

        ThrowIfNotAt(checkedAddress, instance);
        return await TargetAsync(
            instance, await ReadSourceOfSupportedAsync(instance, askVersionAgain: false, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The target of work that no setup check comes before. Such work changes no setting and queues
    /// nothing. It asks for the version again, because another Whisparr can answer at the address.
    /// </summary>
    public async Task<WhisparrTarget?> ResolveConnectedAsync(CancellationToken ct)
        => await ClientAsync(ct).ConfigureAwait(false) is { } instance
            ? await TargetAsync(
                instance, await ReadSourceOfSupportedAsync(instance, askVersionAgain: true, ct).ConfigureAwait(false), ct).ConfigureAwait(false)
            : null;

    /// <summary>Null where no connection is configured.</summary>
    public async Task<WhisparrInstance?> ClientAsync(CancellationToken ct)
    {
        if (await credentials.BindingAsync(ct).ConfigureAwait(false) is not { } binding)
        {
            return null;
        }

        var instance = ClientFor(binding);
        if (_checkedAddress is { } checkedAddress)
        {
            ThrowIfNotAt(checkedAddress, instance);
        }

        return instance;
    }

    public WhisparrInstance ClientFor(WhisparrBinding binding) => new(binding, transport, log);

    /// <summary>
    /// Reads it from a Whisparr that is too old too, so a file such a Whisparr already downloaded is
    /// still imported with its identifier.
    /// </summary>
    public Task<WhisparrAnswer<MetadataSource?>> ReadSourceAsync(WhisparrInstance instance, CancellationToken ct)
        => sources.ReadAsync(instance, ct);

    /// <summary>What a connection test of the stored connection found there.</summary>
    public void Tested(WhisparrBinding binding, ConnectionFailureKind found)
        => sources.HoldSupported(binding, found is ConnectionFailureKind.Connected);

    /// <summary>
    /// Asks again even where Whisparr said the source cannot change. A reinstalled Whisparr answers
    /// at the same address and may read the other source.
    /// </summary>
    public Task<WhisparrAnswer<MetadataSource?>> ReadSourceAgainAsync(WhisparrInstance instance, CancellationToken ct)
    {
        sources.Forget(instance.Binding);
        return sources.ReadAsync(instance, ct);
    }

    // A target has no source where the version is not supported, so every read and action through it is
    // refused before a scene is looked up.
    private async Task<WhisparrAnswer<MetadataSource?>> ReadSourceOfSupportedAsync(
        WhisparrInstance instance, bool askVersionAgain, CancellationToken ct)
    {
        var source = await ReadSourceAsync(instance, ct).ConfigureAwait(false);
        if (source.Outcome is WhisparrOutcome.NoAnswer)
        {
            return source;
        }

        var version = await sources.ReadVersionAsync(instance, askVersionAgain, ct).ConfigureAwait(false);
        return version.Outcome is WhisparrOutcome.Accepted
            ? source
            : new WhisparrAnswer<MetadataSource?>(version.Outcome, version.StatusCode, null);
    }

    private async Task<WhisparrTarget> TargetAsync(
        WhisparrInstance instance, WhisparrAnswer<MetadataSource?> source, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        return new WhisparrTarget(
            instance, source, WhisparrWebPage.AddressFor(stored.WhisparrWebAddress, instance.Binding))
        {
            Unsettled = unsettled,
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
