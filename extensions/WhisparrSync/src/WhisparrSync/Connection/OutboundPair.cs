using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

// What one resolution established. Address is the rebuilt form and is present on a refusal the key
// caused, so that refusal can echo the instance it would have reached.
internal readonly record struct OutboundResolution(WhisparrBinding? Binding, Uri? Address);

// The one place the address and the key an outbound request is built from are resolved.
internal static class OutboundPair
{
    // The address comes from the row that holds the key, so the two cannot be observed from either
    // side of a save that changed both and one instance's key cannot be posted to another.
    // Null rather than a binding over an empty pair, so an unconfigured connection reaches nothing
    // that could make a request.
    internal static async Task<WhisparrBinding?> BindingAsync(
        CredentialPort credentials, CancellationToken ct)
        => (await ResolveAsync(credentials, ct).ConfigureAwait(false)).Binding;

    internal static async Task<OutboundResolution> ResolveAsync(
        CredentialPort credentials, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var held = await credentials.ReadConnectionAsync(ct).ConfigureAwait(false);
        var apiKey = held?.ApiKey;

        return ConnectionTester.TryReadConnection(held?.Address, apiKey, out var baseAddress)
            ? new OutboundResolution(new WhisparrBinding(baseAddress, apiKey), baseAddress)
            : new OutboundResolution(null, baseAddress);
    }
}
