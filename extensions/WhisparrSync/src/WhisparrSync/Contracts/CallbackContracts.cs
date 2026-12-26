using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>Whether this product's callback is registered on the connected instance.</summary>
/// <remarks>
/// Three values, not a boolean. <see cref="NotCheckedYet"/> is never stored or rendered as
/// <see cref="NotRegistered"/>: "we have not looked" and "it is not there" send a user somewhere
/// different.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RegistrationStatus
{
    /// <summary>Nothing has asked this instance yet. The value a connection starts at.</summary>
    NotCheckedYet,

    /// <summary>A read of this instance's notifications found this product's registration.</summary>
    Registered,

    /// <summary>A read of this instance's notifications found no registration of this product's.</summary>
    NotRegistered,
}

/// <summary>Where an inbound callback carried the secret it presented.</summary>
/// <remarks>
/// The two positions have different confidentiality: an address is written to the access log of every
/// proxy and load balancer on the delivery path, and a header is not.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum CallbackSecretPosition
{
    /// <summary>In the address, where intermediaries log it.</summary>
    Address,

    /// <summary>Somewhere other than the address.</summary>
    OutOfBand,
}

/// <summary>The import callback, as the settings page reads it.</summary>
/// <remarks>
/// <c>RegisteredAddress</c> carries no secret. <c>CoveAddress</c> is the part of it before this
/// extension's own route: the address Whisparr is given for Cove. The secret travels in the request header
/// <c>SecretHeader</c> names, both in a registration and in a webhook added by hand under Whisparr's
/// Headers, because an address is written to the access log of every proxy on the delivery path.
/// <c>Secret</c> is offered alone for that hand-added header, never inside an address.
/// <para>
/// <c>LastEventSecretPosition</c> is null when no callback has arrived. <c>LastImportAtUtc</c> is null
/// when no import has arrived, which is the "registered, no imports received yet" tell: Whisparr's
/// check of the address moves the first and not the second. <c>Refusal</c> is present only after a registration whose read-back
/// did not find the address that was sent, so it reports what the notification now says rather than
/// what the write answered. <c>Unreached</c> is empty except in the answer to a registration whose
/// addresses Whisparr reached none of, where it lists each address tried, in the order tried, with
/// what stopped Whisparr.
/// </para>
/// <para>
/// <c>RegistrationIsSafe</c> false means this Cove could sign the operator out when Whisparr calls
/// the address, so the surface says so before the gesture rather than after it. Whisparr verifies a
/// webhook by posting to it, and a Cove with sign-in off may read that post as an instance reachable
/// from outside its own machine and turn sign-in on for good.
/// <para>
/// Whether it does turn on depends on the address Whisparr calls, its source and the host's own
/// trusted-host and proxy lists, which this product cannot compute. So this reports the risk and
/// the registration still goes ahead: a product that refused on it would block the setups where the
/// host would have allowed the call.
/// </para>
/// </para>
/// </remarks>
public sealed record CallbackView(
    RegistrationStatus Status,
    string RegisteredAddress,
    string SecretHeader,
    string Secret,
    CallbackSecretPosition? LastEventSecretPosition,
    DateTimeOffset? LastImportAtUtc,
    string? Refusal,
    bool RegistrationIsSafe,
    string CoveAddress,
    IReadOnlyList<UnreachedAddress> Unreached);

/// <summary>An address Whisparr's test of the webhook did not reach, and why.</summary>
/// <remarks>
/// <c>Address</c> is the address given for Cove, without this extension's route. <c>Reason</c> is
/// "the connection was refused", "no answer", Whisparr's own words, or, for an entered address that
/// is not a full URL and was not tested, that it is not one.
/// </remarks>
public sealed record UnreachedAddress(string Address, string Reason);

/// <summary>One request to register the callback in the connected instance.</summary>
/// <remarks>
/// The address is one a person entered, and is the only one Whisparr tests. Null or blank asks Cove
/// to try the addresses it can find for itself. Only the part up to where this extension's own
/// route begins is honoured, and the secret registered is always this product's own.
/// </remarks>
public sealed record RegisterCallbackRequest(string? CallbackAddress);
