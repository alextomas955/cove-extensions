using WhisparrSync.Connection;

namespace WhisparrSync.Whisparr;

/// <summary>One value a Webhook registration sets, in the shape that field's own schema declares.</summary>
public sealed record WhisparrFieldValue(string Name, object Value);

/// <summary>How a registration carries a secret off the address it registers.</summary>
/// <remarks>The header is the one a callback from the instance carries the secret in.</remarks>
public sealed record OutOfBandSecretField(
    IReadOnlyList<WhisparrFieldValue> Fields,
    string ArrivesAsHeader);

// The Webhook connection's list-of-headers settings field carries the secret as a custom request
// header. The header name is this extension's, declared on the inbound side.
internal static class WebhookSecretHeader
{
    internal const string HeadersField = "headers";

    internal static OutOfBandSecretField Carry(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        return new OutOfBandSecretField(
            [
                new WhisparrFieldValue(
                    HeadersField,
                    new[] { new { key = CallbackSecret.CustomHeaderName, value = secret } }),
            ],
            CallbackSecret.CustomHeaderName);
    }
}
