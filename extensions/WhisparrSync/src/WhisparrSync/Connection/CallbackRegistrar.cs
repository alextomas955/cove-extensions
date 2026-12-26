using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>What one registration did.</summary>
/// <remarks>
/// <c>Reached</c> is the candidate Whisparr reached. Where it reached none, that is null and
/// <c>Unreached</c> says why for each.
/// </remarks>
internal sealed record CallbackRegistration(
    WebhookRegistration Outcome, string? Reached, IReadOnlyList<UnreachedAddress> Unreached);

/// <summary>Registers the import webhook on the connected Whisparr and stores what came of it.</summary>
internal sealed class CallbackRegistrar(
    OptionsWriter options,
    CallbackSecretPort secrets,
    ImportWebhook webhook,
    SerialGate<ImportWebhook> registrations,
    MachineAddressSource machineAddresses,
    ExtensionIdentity extension,
    TimeProvider clock)
{
    /// <summary>The addresses for Whisparr to test, or none where what was entered is not a full address.</summary>
    /// <remarks>
    /// An entered address contributes only its scheme, host, port and path prefix, and is the only one
    /// tested: the answer would otherwise report on addresses the person did not enter.
    /// </remarks>
    /// <param name="entered">The address a person typed, or blank to look for one.</param>
    /// <param name="held">The address Cove is known by now, tried first when none was typed.</param>
    /// <param name="scheme">The scheme the request arrived on.</param>
    /// <param name="localPort">The port the request arrived on.</param>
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
    /// Has Whisparr test each candidate, registers the first it reached and stores that one as the
    /// callback host.
    /// </summary>
    public async Task<CallbackRegistration> RegisterAsync(
        WhisparrInstance instance, IReadOnlyList<string> candidates, CancellationToken ct)
    {
        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);

        // Gated, because a registration finds this product's webhook and then creates or updates it:
        // two registrations overlapping that pair both find none and both create one. Whisparr accepts
        // the second even when the address matches, so every import event is then delivered twice.
        // This prevents a duplicate and does not repair one, since no route here issues a delete.
        var outcome = await registrations.RunAsync(
            webhook,
            (held, token) => held.RegisterAsync(
                instance,
                [.. candidates.Select(candidate => CallbackAddress.WithoutSecret(candidate, extension.Id))],
                secret,
                token),
            ct).ConfigureAwait(false);
        // The outcome's tests are in the order the candidates were offered, and end with one that passed.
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

        // Folded onto the connection the gate reloads, not onto the copy read before the call. The
        // registration is an outbound round trip, the longest window another writer of this record
        // has to commit in, and the secret-position write is one such writer on every delivery.
        // A writer that moved the address in that window leaves the status unwritten: it describes
        // an instance the row no longer names. Where Whisparr's list could not be read, the status of
        // the last check that read it stays.
        //
        // The host Whisparr reached is stored only once Whisparr holds it, even when it equals the host
        // the request arrived on, so a later request from a different host does not move the
        // address. A refused one is not stored, so the page goes on naming the address Whisparr
        // delivers to.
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
