using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace WhisparrSync.Whisparr;

/// <summary>
/// One Whisparr address and its key, kept together so a caller cannot take each from a different
/// Whisparr.
/// </summary>
/// <remarks>
/// Validated where it is built. It has no positional parameters, so a <c>with</c> expression cannot
/// step around that. The record does not render the key, so logging one cannot disclose it.
/// </remarks>
/// <exception cref="ArgumentException">
/// The address is relative or on a scheme other than http or https, or the key is blank.
/// </exception>
internal sealed record WhisparrBinding
{
    public WhisparrBinding(Uri baseAddress, string apiKey)
    {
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

    // Rebuilt from scheme, authority and path. The authority carries no user-info, so credentials
    // in the typed address cannot reach a log line, a response or a request.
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

    // baseAddress is still set on a refusal the key caused, so that refusal can echo it.
    internal static bool TryReadConnection(
        string? address,
        [NotNullWhen(true)] string? apiKey,
        [NotNullWhen(true)] out Uri? baseAddress)
        => TryReadAddress(address, out baseAddress) && !string.IsNullOrWhiteSpace(apiKey);

    // The address a request would use, without its trailing separators. Text with no scheme is only
    // trimmed, so it is refused rather than guessed at.
    internal static string NormaliseAddress(string? address)
        => (TryReadAddress(address, out var read) ? read.AbsoluteUri : address ?? "").Trim().TrimEnd('/');

    // A trailing separator, letter case and a scheme's default port do not count as an edit, so
    // none of them discards what was read at the address before it.
    internal static bool IsSameAddress(string? left, string? right)
        => string.Equals(NormaliseAddress(left), NormaliseAddress(right), StringComparison.OrdinalIgnoreCase);

    public Uri BaseAddress { get; }

    public string ApiKey { get; }

    /// <summary>
    /// Which Whisparr this is. Two behind one reverse proxy can differ by the path alone, so the
    /// path counts. The key does not: a changed key at the same address is the same Whisparr.
    /// </summary>
    internal string Instance => BaseAddress.GetLeftPart(UriPartial.Path).TrimEnd('/');

    /// <summary>
    /// Names one entry of this Whisparr: a digest of the key, then the entry's id. An entry made
    /// again after a delete has another id, and a new Whisparr has another key, so neither matches
    /// a stored name. Whisparr's API leaves the entry's added date empty.
    /// </summary>
    internal string EntryName(int? entryId)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ApiKey)))}:{entryId}");

    public override string ToString()
        => new StringBuilder(nameof(WhisparrBinding))
            .Append(" { BaseAddress = ").Append(BaseAddress)
            .Append(" }")
            .ToString();
}
