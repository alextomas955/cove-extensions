using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Callback;

/// <summary>
/// <c>Reached</c> is the candidate Whisparr reached. Where it is null, <c>Unreached</c> says why
/// for each.
/// </summary>
internal sealed record CallbackRegistration(
    WebhookRegistration Outcome, string? Reached, IReadOnlyList<UnreachedAddress> Unreached);

internal sealed class CallbackRegistrar(
    OptionsWriter options,
    CallbackSecretPort secrets,
    ImportWebhook webhook,
    SerialGate<ImportWebhook> registrations,
    MachineAddressSource machineAddresses,
    ExtensionIdentity extension,
    TimeProvider clock)
{
    /// <summary>The addresses for Whisparr to test, or none where <paramref name="entered"/> is not
    /// a full address.</summary>
    /// <remarks>An entered address is the only one tested, so the answer names no address the user
    /// did not enter.</remarks>
    /// <param name="held">The address Cove is known by now, tried first when the user entered
    /// none.</param>
    public IReadOnlyList<string> CandidatesFor(string? entered, string held, string scheme, int localPort)
    {
        if (string.IsNullOrWhiteSpace(entered))
        {
            return CallbackCandidates.For(held, scheme, localPort, machineAddresses());
        }

        var host = CallbackAddress.HostPartOf(entered, extension.Id);
        return host.Length > 0 ? [host] : [];
    }

    /// <summary>
    /// Registers the first candidate Whisparr reached and stores it as the callback host.
    /// </summary>
    public async Task<CallbackRegistration> RegisterAsync(
        WhisparrInstance instance, IReadOnlyList<string> candidates, CancellationToken ct)
    {
        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);

        // Gated. Two overlapping registrations would both find no webhook and both create one, and
        // Whisparr would then deliver every import twice. Nothing here deletes a duplicate.
        var outcome = await registrations.RunAsync(
            webhook,
            (held, token) => held.RegisterAsync(
                instance,
                [.. candidates.Select(candidate => CallbackAddress.WithoutSecret(candidate, extension.Id))],
                secret,
                token),
            ct).ConfigureAwait(false);
        // The outcome's tests are in the order the candidates were offered, and end with one that
        // passed.
        string? reached = null;
        var unreached = new List<UnreachedAddress>();
        foreach (var (candidate, notReached) in candidates.Zip(outcome.Tests))
        {
            if (notReached is { } reason)
            {
                unreached.Add(new UnreachedAddress(candidate, reason));
            }
            else
            {
                reached = candidate;
            }
        }

        // Applied to the connection as the gate reloads it, because another writer can commit
        // during the round trip. If the address moved in that time, nothing is written: the status
        // is about a Whisparr the row no longer names. Where Whisparr's list could not be read, the
        // earlier status stays.
        //
        // The host is stored only once Whisparr holds it, even when it equals the host the request
        // arrived on, so a later request on another host does not move the address. A refused one
        // is not stored, so the page goes on naming the address Whisparr delivers to.
        var keptHost = outcome.Refusal is null ? reached : null;
        await options.MutateCheckingAddressAsync(
            instance.Binding.BaseAddress.ToString(),
            (fresh, stillThere) => fresh with
            {
                CallbackHost = keptHost ?? fresh.CallbackHost,
                Connection = stillThere && outcome.Status is not RegistrationStatus.NotCheckedYet
                    ? fresh.ConnectionOrNew(clock.GetUtcNow()) with { CallbackRegistration = outcome.Status }
                    : fresh.Connection,
            },
            ct).ConfigureAwait(false);

        return new CallbackRegistration(outcome, reached, reached is null ? unreached : []);
    }
}
