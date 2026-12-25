using System.Net;
using WhisparrSync.Contracts;

namespace WhisparrSync.Connection;

/// <summary>Moves the import webhook when the address Whisparr holds for Cove stopped being Cove's.</summary>
/// <remarks>
/// A container can come back from a restart with another address. Whisparr then calls the old one,
/// and neither side reports it.
/// </remarks>
internal sealed class CallbackRepair(
    CallbackAddressing addressing, CallbackRegistering registering, string extensionId)
{
    /// <summary>
    /// Where the stored address is a private one this machine does not have, has Whisparr test it
    /// and this machine's own addresses, and registers the first it reaches.
    /// </summary>
    /// <remarks>
    /// The stored address is tested first and stays where Whisparr reaches it: a published container
    /// port answers on an address of the Docker host. A webhook that was removed or readdressed in
    /// Whisparr is left as it is.
    /// </remarks>
    /// <returns>True where Whisparr reached the stored address, so there is no need to ask again.</returns>
    public async Task<bool> RunAsync(CancellationToken ct)
    {
        var stored = (await addressing.Options.LoadAsync(ct).ConfigureAwait(false)).CallbackHost;
        var machine = registering.MachineAddresses();
        if (!Uri.TryCreate(stored, UriKind.Absolute, out var held)
            || !IPAddress.TryParse(held.Host, out var address)
            || !CallbackCandidates.IsPrivateIPv4(address)
            || machine.Contains(address))
        {
            return false;
        }

        if ((await OutboundPair.ResolveAsync(registering.Credentials, ct).ConfigureAwait(false)).Binding
            is not { } binding)
        {
            return false;
        }

        var registered = await registering.Notifications.ReadAsync(binding, ct).ConfigureAwait(false);
        if (registered.Status is not RegistrationStatus.Registered
            || CallbackAddress.HostPartOf(registered.StoredAddress, extensionId) != stored)
        {
            return false;
        }

        var registration = await registering.RegisterAsync(
            addressing.Options,
            binding,
            CallbackCandidates.For(stored, held.Scheme, held.Port, machine),
            extensionId,
            await addressing.Secrets.EnsureAsync(addressing.Clock.GetUtcNow(), ct).ConfigureAwait(false),
            ct).ConfigureAwait(false);
        return registration.Reached == stored;
    }
}
