using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>The address and key one connection test is taken against.</summary>
/// <remarks>
/// The key travels in, never out. Nothing on the response side carries it back, so a browser that
/// submitted one cannot read it again from any answer this extension gives.
/// </remarks>
public sealed record ConnectionTestRequest(string? Address, string? ApiKey);

/// <summary>What one connection attempt turned out to be.</summary>
/// <remarks>
/// The four refusals are distinct values on purpose and must never be collapsed into one generic
/// failure: each sends the user somewhere different. The backend answers with a kind, and the
/// sentence a user reads is a frontend constant, so no server value reaches the copy except through
/// a named field on the view.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ConnectionFailureKind
{
    /// <summary>An instance this product manages answered. Not a refusal.</summary>
    Connected,

    /// <summary>The address or the key was not supplied, so no request was made.</summary>
    NotConfigured,

    /// <summary>Nothing answered.</summary>
    Unreachable,

    /// <summary>Something answered and rejected the key.</summary>
    KeyRejected,

    /// <summary>Something answered, but not as the Whisparr API.</summary>
    NotTheWhisparrApi,

    /// <summary>
    /// The Whisparr API answered, on a version this product does not manage. Only a version whose
    /// major is 5 is managed.
    /// </summary>
    VersionNotManaged,
}

/// <summary>The result of one connection test, as the settings page reads it.</summary>
/// <remarks>
/// Discloses no API key and no response body: only a classified kind and the named values a sentence
/// needs. That keeps the route from working as a request-forwarding oracle. A caller who aims it at
/// an internal address learns which kind applied, never what answered.
/// <para>
/// <c>Version</c> is the instance's own version string, character for character as it sent it, and
/// is present on a success and on a refusal that names the version found. <c>OtherApplication</c>
/// is the <c>appName</c> received when it was not this product's, so the refusal names what actually
/// answered. <c>Address</c> has any credentials in it removed.
/// </para>
/// </remarks>
public sealed record ConnectionTestView(
    ConnectionFailureKind Kind,
    string? Version,
    string? OtherApplication,
    string? Address)
{
    /// <summary>A refusal taken before any request was made.</summary>
    public static ConnectionTestView NotConfigured(string? address)
        => new(ConnectionFailureKind.NotConfigured, null, null, address);
}
