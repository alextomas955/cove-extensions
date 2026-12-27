using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Answers the Whisparr that the stored connection names. The only maker of a client.</summary>
/// <remarks>
/// The address and the key are a stored setting, read together for each request, so a client never
/// predates the connection it describes. A client is cheap: it holds no connection and no buffer.
/// </remarks>
internal sealed class WhisparrTargets(
    OptionsStore options,
    CredentialPort credentials,
    WhisparrTransport transport,
    MetadataSourcePort sources,
    SetupReadingHold setup,
    TimeProvider clock,
    ILogger<WhisparrTargets> log)
{
    private string? _checkedAddress;

    /// <summary>States the address the setup checks of this request passed for.</summary>
    /// <remarks>
    /// Every client of this request at another address then throws
    /// <see cref="ConnectionChangedException"/>, so a save made after the checks cannot send an action
    /// to an instance they never read.
    /// </remarks>
    public void CheckedAt(string? address) => _checkedAddress = address;

    /// <summary>The target of a request, or null where no connection is configured.</summary>
    /// <remarks>
    /// Reads the source as not answered, and sends nothing, while the held setup reading says the
    /// instance is unreachable. Every open page asks on load, and each request to an instance that is
    /// down waits out the time limit and logs a warning.
    /// </remarks>
    /// <exception cref="ConnectionChangedException">The setup checks passed for another address.</exception>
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

    /// <summary>The target of a run whose own setup checks passed for <paramref name="checkedAddress"/>.</summary>
    /// <remarks>
    /// Reads the source whatever the held setup reading says. A run can start seconds after a page took
    /// that reading, with the instance answering again.
    /// </remarks>
    /// <exception cref="ConnectionChangedException">The stored connection names another address.</exception>
    public async Task<WhisparrTarget?> ResolveForRunAsync(string? checkedAddress, CancellationToken ct)
    {
        if (await ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return null;
        }

        ThrowIfNotAt(checkedAddress, instance);
        return await TargetAsync(
            instance, await ReadSourceAsync(instance, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    /// <summary>The target of work that no setup check comes before. Changes no setting and queues nothing.</summary>
    public async Task<WhisparrTarget?> ResolveConnectedAsync(CancellationToken ct)
        => await ClientAsync(ct).ConfigureAwait(false) is { } instance
            ? await TargetAsync(
                instance, await ReadSourceAsync(instance, ct).ConfigureAwait(false), ct).ConfigureAwait(false)
            : null;

    /// <summary>The client of the stored connection, or null where none is configured.</summary>
    /// <exception cref="ConnectionChangedException">The setup checks passed for another address.</exception>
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

    public WhisparrInstance ClientFor(WhisparrBinding binding) => new(binding, transport, clock, log);

    public Task<WhisparrAnswer<MetadataSource?>> ReadSourceAsync(WhisparrInstance instance, CancellationToken ct)
        => sources.ReadAsync(instance, ct);

    /// <summary>The source, asked for again even where the instance said it cannot change.</summary>
    /// <remarks>A reinstalled Whisparr answers at the same address and may read the other source.</remarks>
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
