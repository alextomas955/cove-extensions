using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace WhisparrSync.Whisparr;

/// <summary>One reachable Whisparr instance: where it is, and the key.</summary>
/// <remarks>
/// Validated where it is built, so a binding that exists is one a request can be sent on. The
/// address is rebuilt from scheme, authority and path, so user-info a person embedded cannot travel
/// on it. The key is kept out of what the record renders, because a value carrying a secret
/// discloses it wherever it is logged or recorded.
/// <para>
/// The two are held together rather than beside each other so a caller cannot take a key from one
/// instance and an address from another.
/// </para>
/// <para>
/// Declared without positional parameters so the validation cannot be stepped around by a
/// <c>with</c> expression.
/// </para>
/// </remarks>
/// <exception cref="ArgumentException">
/// The address is relative or on a scheme other than http or https, or the key is blank.
/// </exception>
internal sealed record WhisparrBinding
{
    public WhisparrBinding(Uri baseAddress, string apiKey)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);

        if (!TryReadAddress(baseAddress.OriginalString, out var addressable))
        {
            throw new ArgumentException(
                "A Whisparr address must be an absolute http or https URL.", nameof(baseAddress));
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("A Whisparr binding carries a key.", nameof(apiKey));
        }

        BaseAddress = addressable;
        ApiKey = apiKey;
    }

    // Rebuilt from scheme, authority and path rather than used as typed. The authority carries no
    // user-info, so credentials a user embedded cannot reach a log line, a response body or the
    // outbound request.
    internal static bool TryReadAddress(string? address, [NotNullWhen(true)] out Uri? baseAddress)
    {
        baseAddress = null;
        if (string.IsNullOrWhiteSpace(address)
            || !Uri.TryCreate(address.Trim(), UriKind.Absolute, out var parsed)
            || !WhisparrTransport.IsAddressable(parsed))
        {
            return false;
        }

        baseAddress = new Uri(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{parsed.Scheme}://{parsed.Authority}{parsed.AbsolutePath}"));
        return true;
    }

    public Uri BaseAddress { get; }

    public string ApiKey { get; }

    /// <summary>Which instance this binding names, as two bindings are compared for being one.</summary>
    /// <remarks>
    /// The address, never the key: a key changed against the same address still
    /// names the same instance, and a value carrying a secret discloses it wherever it is recorded.
    /// <para>
    /// The address down to its path, not its authority: TryReadAddress keeps a stored address's URL
    /// base, so two instances behind one reverse proxy differ by that base alone. The trailing
    /// separator is trimmed to agree with NormaliseAddress, which decides what a connection save
    /// calls the same instance.
    /// </para>
    /// </remarks>
    internal string Instance => BaseAddress.GetLeftPart(UriPartial.Path).TrimEnd('/');

    public override string ToString()
        => new StringBuilder(nameof(WhisparrBinding))
            .Append(" { BaseAddress = ").Append(BaseAddress)
            .Append(" }")
            .ToString();
}
