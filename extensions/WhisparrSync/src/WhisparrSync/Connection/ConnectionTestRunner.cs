using WhisparrSync.Contracts;
using WhisparrSync.Options;

namespace WhisparrSync.Connection;

/// <summary>
/// The two ways a connection test is asked for, and what each one is allowed to record.
/// </summary>
internal sealed class ConnectionTestRunner(
    ConnectionTester tester,
    OptionsStore options,
    OptionsWriteGate gate,
    CredentialPort credentials,
    TimeProvider clock)
{
    // Tests an address and key supplied with the request. Records no version reading: the instance
    // it reached may be one the user is only considering rather than the stored one.
    public async Task<ConnectionTestView> TestTransientAsync(
        string? address, string? apiKey, CancellationToken ct)
    {
        var view = await tester.TestAsync(address, apiKey, ct).ConfigureAwait(false);
        if (!InstanceAnswered(view.Kind))
        {
            return view;
        }

        var reachableAt = clock.GetUtcNow();

        // Compared against the address stored when the gate is held, not the one read earlier: a
        // settings save committed while the probe was in flight may have moved it, and this result
        // then describes an instance the row no longer names.
        await ConnectionTester.FoldCheckingAddressAsync(
            gate,
            options,
            credentials,
            address,
            (stored, stillThere) => stillThere && stored.Connection is { } connection
                ? stored with { Connection = connection with { LastReachableAtUtc = reachableAt } }
                : stored,
            ct).ConfigureAwait(false);
        return view;
    }

    // Tests the stored connection. The only path that records a version reading, and only on a
    // success, because it is the one call that knows the instance it reached is the stored one.
    public async Task<ConnectionTestView> TestStoredAsync(CancellationToken ct)
    {
        // Resolved the way every outbound request is, so this reports on the instance a request
        // would reach. A probe of the options address would answer for a connection nothing sends
        // to once a save has moved the row the key sits in. The refusal for an unconfigured
        // connection comes from the same resolution, so nothing here could make a request without
        // both settings.
        var resolution = await OutboundPair.ResolveAsync(credentials, ct).ConfigureAwait(false);
        if (resolution.Binding is not { } binding)
        {
            return ConnectionTestView.NotConfigured(
                resolution.Missing!.Value, resolution.Address?.ToString());
        }

        var view = await tester
            .TestAsync(binding.BaseAddress.ToString(), binding.ApiKey, ct)
            .ConfigureAwait(false);
        if (!InstanceAnswered(view.Kind))
        {
            return view;
        }

        var now = clock.GetUtcNow();
        var connected = view.Kind == ConnectionFailureKind.Connected;

        // Applied to the connection the gate loads, not the one read before the probe: another writer
        // may have committed to the same record while the instance was being asked. Where that
        // writer moved the address, none of the readings is applied: the view still reports
        // the probe that was actually made, and it is only the record that is withheld.
        await ConnectionTester.FoldCheckingAddressAsync(
            gate,
            options,
            credentials,
            binding.BaseAddress.ToString(),
            (fresh, stillThere) => stillThere
                ? fresh with { Connection = Recording(fresh.Connection ?? new WhisparrSyncConnection()) }
                : fresh,
            ct).ConfigureAwait(false);
        return view;

        WhisparrSyncConnection Recording(WhisparrSyncConnection current)
            => connected
                ? current with
                {
                    LastReachableAtUtc = now,
                    RecordedVersion = view.Version,
                    VersionVerifiedAtUtc = now,
                }
                : current with { LastReachableAtUtc = now };
    }

    // A rejected key counts as an answer: the instance was reached.
    private static bool InstanceAnswered(ConnectionFailureKind kind)
        => kind is not (ConnectionFailureKind.NotConfigured or ConnectionFailureKind.Unreachable);
}
