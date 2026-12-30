using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>The key is only ever sent in. No answer of this extension carries it back.</summary>
public sealed record ConnectionTestRequest(string? Address, string? ApiKey);

/// <summary>
/// The browser words each kind, so no text that the address answered with reaches the page except
/// through a named field of <see cref="ConnectionTestView"/>.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ConnectionFailureKind
{
    Connected,

    /// <summary>The address or the key was not supplied, so no request was made.</summary>
    NotConfigured,

    Unreachable,

    KeyRejected,

    /// <summary>Something answered, but not as the Whisparr API.</summary>
    NotWhisparr,

    /// <summary>Only a version whose major is 5 is managed.</summary>
    VersionNotManaged,

    /// <summary>A Whisparr v5 build from before the oldest one this extension works with.</summary>
    VersionTooOld,
}

/// <summary>
/// Carries no API key and no response body. A caller who tests an internal address learns only
/// which kind applied, never what answered there.
/// </summary>
/// <remarks>
/// <c>Version</c> is Whisparr's version string as it sent it. <c>OtherApplication</c> is the
/// <c>appName</c> received where it was not Whisparr's. <c>Address</c> has any credentials in it
/// removed.
/// </remarks>
public sealed record ConnectionTestView(
    ConnectionFailureKind Kind,
    string? Version,
    string? OtherApplication,
    string? Address)
{
    public static ConnectionTestView NotConfigured(string? address)
        => new(ConnectionFailureKind.NotConfigured, null, null, address);
}
