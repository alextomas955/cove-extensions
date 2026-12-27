using WhisparrSync.Contracts;

namespace WhisparrSync.Connection;

internal sealed class ConnectionTestRunner(
    ConnectionTester tester,
    OptionsWriter options,
    CredentialPort credentials,
    TimeProvider clock)
{
    // Tests what the request supplied. Records no version, because the user may only be considering
    // this Whisparr.
    public async Task<ConnectionTestView> TestTransientAsync(
        string? address, string? apiKey, CancellationToken ct)
    {
        var view = await tester.TestAsync(address, apiKey, ct).ConfigureAwait(false);
        if (view.Kind is not ConnectionFailureKind.Connected)
        {
            return view;
        }

        var reachableAt = clock.GetUtcNow();

        // Checked against the address stored when the gate is held, because a save during the test
        // may have moved it.
        await options.MutateCheckingAddressAsync(
            address,
            (stored, stillThere) => stillThere && stored.Connection is { } tested
                ? stored with { Connection = tested with { LastReachableAtUtc = reachableAt } }
                : stored,
            ct).ConfigureAwait(false);
        return view;
    }

    // Tests the stored connection. The only path that records a version.
    public async Task<ConnectionTestView> TestStoredAsync(CancellationToken ct)
    {
        // Resolved the way every request is, so this reports on the Whisparr a request would reach.
        var resolution = await credentials.ResolveAsync(ct).ConfigureAwait(false);
        if (resolution.Binding is not { } binding)
        {
            return ConnectionTestView.NotConfigured(resolution.Address?.ToString());
        }

        var view = await tester
            .TestAsync(binding.BaseAddress.ToString(), binding.ApiKey, ct)
            .ConfigureAwait(false);
        if (view.Kind is not ConnectionFailureKind.Connected)
        {
            return view;
        }

        var now = clock.GetUtcNow();

        // Applied to the connection as the gate reloads it. Where a save moved the address during
        // the test, nothing is recorded, and the view still reports the test that was made.
        await options.MutateCheckingAddressAsync(
            binding.BaseAddress.ToString(),
            (fresh, stillThere) => stillThere
                ? fresh with
                {
                    Connection = fresh.ConnectionOrNew(now) with
                    {
                        LastReachableAtUtc = now,
                        RecordedVersion = view.Version,
                    },
                }
                : fresh,
            ct).ConfigureAwait(false);
        return view;
    }
}
