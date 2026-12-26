using Cove.Core.Interfaces;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>What both callback routes and the repair need to state the address this extension answers on.</summary>
/// <remarks>
/// Cove's configuration says whether its sign-in is on. While it is off, Cove reads a call from
/// outside this machine, which is what a delivery is, as an instance that anyone can reach: it turns
/// sign-in on, keeps it on, and refuses that call. So no address is shown until sign-in is on. Cove
/// changes the setting while it runs, so it is read for each answer and never kept.
/// </remarks>
internal sealed record CallbackAddressing(
    OptionsStore Options,
    CallbackSecretPort Secrets,
    CoveConfiguration Configuration,
    TimeProvider Clock);

/// <summary>What registering additionally needs to write the notification into an instance.</summary>
/// <remarks>
/// The gate serialises the options write against every other writer, and the registration gate
/// closes the window spanning the write and the read-back that follows it. The machine's addresses
/// are where Cove looks for itself when nobody entered an address.
/// </remarks>
internal sealed record CallbackRegistering(
    OptionsWriteGate Gate,
    CredentialPort Credentials,
    NotificationPort Notifications,
    SerialGate<NotificationPort> Registrations,
    MachineAddressSource MachineAddresses,
    TimeProvider Clock)
{
    /// <summary>
    /// Has Whisparr test each candidate, registers the first it reached and stores that one as the
    /// callback host.
    /// </summary>
    public async Task<CallbackRegistration> RegisterAsync(
        OptionsStore options,
        WhisparrBinding binding,
        IReadOnlyList<string> candidates,
        string extensionId,
        string secret,
        CancellationToken ct)
    {
        // Gated, because the port finds this product's notification and then creates or updates it:
        // two registrations overlapping that pair both find none and both create one. Whisparr accepts
        // the second even when the address matches, so every import event is then delivered twice.
        // This prevents a duplicate and does not repair one, since no route here issues a delete.
        var outcome = await Registrations.RunAsync(
            Notifications,
            (notifications, token) => notifications.RegisterAsync(
                binding,
                [.. candidates.Select(candidate => CallbackAddress.WithoutSecret(candidate, extensionId))],
                secret,
                token),
            ct).ConfigureAwait(false);
        // The outcome's tests are in the order the candidates were offered.
        var reached = candidates.Zip(outcome.Tests)
            .FirstOrDefault(pair => pair.Second.Reason is null).First;

        // Folded onto the connection the gate reloads, not onto the copy read before the call. The
        // registration is an outbound round trip, the longest window another writer of this record
        // has to commit in, and the secret-position write is one such writer on every delivery.
        // A writer that moved the address in that window leaves the status unwritten: it describes
        // an instance the row no longer names.
        //
        // The host Whisparr reached is stored only once Whisparr holds it, even when it equals the host
        // the request arrived on, so a later request from a different host does not move the
        // address. A refused one is not stored, so the page goes on naming the address Whisparr
        // delivers to.
        var keptHost = outcome.Refusal is null ? reached : null;
        var persisted = await ConnectionTester.FoldCheckingAddressAsync(
            Gate,
            options,
            Credentials,
            binding.BaseAddress.ToString(),
            (fresh, stillThere) => fresh with
            {
                CallbackHost = keptHost ?? fresh.CallbackHost,
                Connection = stillThere
                    ? fresh.ConnectionOrNew(Clock.GetUtcNow()) with { CallbackRegistration = outcome.Status }
                    : fresh.Connection,
            },
            ct).ConfigureAwait(false);

        return new CallbackRegistration(outcome, reached, persisted);
    }
}

/// <summary>What one registration did, and the options as they were stored after it.</summary>
/// <remarks><c>Reached</c> is the candidate Whisparr reached, or null where it reached none.</remarks>
internal sealed record CallbackRegistration(
    CallbackRegistrationOutcome Outcome, string? Reached, WhisparrSyncOptions Persisted);
