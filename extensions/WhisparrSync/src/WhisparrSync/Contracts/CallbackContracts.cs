using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RegistrationStatus
{
    /// <summary>
    /// Nothing has read Whisparr's connections yet. Never shown as <see cref="NotRegistered"/>,
    /// because the user has to do something else about it.
    /// </summary>
    NotCheckedYet,

    Registered,

    NotRegistered,
}

/// <summary>
/// An address is written to the access log of every proxy on the way to Cove. A header is not.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum CallbackSecretPosition
{
    Address,

    OutOfBand,
}

/// <summary>What stopped a registration, other than an address Whisparr cannot reach.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RegistrationRefusalKind
{
    /// <summary>The write got no answer, so the webhook can be there.</summary>
    NotFinished,

    /// <summary>
    /// Whisparr took the write, and its list of connections could not be read after it.
    /// </summary>
    NotConfirmed,

    /// <summary>Whisparr took the write, and its list does not hold what was sent.</summary>
    NotKept,

    /// <summary>What Whisparr offers or holds could not be read, so nothing was sent.</summary>
    NotSent,

    NoWebhookOffered,

    /// <summary>Another connection in Whisparr has the name.</summary>
    NameInUse,

    /// <summary>Whisparr turned the write down for another reason.</summary>
    Refused,
}

/// <summary>
/// <c>WhisparrSaid</c> is Whisparr's own text, without the secret, and null where it gave none.
/// <c>KeepsEarlierWebhook</c> is true where Whisparr refused the change and still lists the webhook
/// it had, which goes on delivering.
/// </summary>
public sealed record RegistrationRefusal(
    RegistrationRefusalKind Kind, string? WhisparrSaid, bool KeepsEarlierWebhook);

/// <summary>The import callback, as the settings page reads it.</summary>
/// <remarks>
/// <c>Secret</c> is shown for the header <c>SecretHeader</c> names, never inside an address,
/// because every proxy on the way to Cove logs the address.
/// <para>
/// <c>RegistrationIsSafe</c> false warns the user before they register. Whisparr verifies a webhook
/// by posting to it, and a Cove with sign-in off may read that post as access from outside its own
/// machine and turn sign-in on for good. Whether it does depends on Cove's trusted-host and proxy
/// lists, which this extension cannot compute, so registering is not refused.
/// </para>
/// <para>
/// <c>CoveAddress</c> is the part of <c>RegisteredAddress</c> before this extension's route.
/// Whisparr's check of the address sets <c>LastEventSecretPosition</c> and not
/// <c>LastImportAtUtc</c>. <c>Unreached</c> lists each address tried, in order, where Whisparr
/// reached none of them.
/// </para>
/// </remarks>
public sealed record CallbackView(
    RegistrationStatus Status,
    string RegisteredAddress,
    string SecretHeader,
    string Secret,
    CallbackSecretPosition? LastEventSecretPosition,
    DateTimeOffset? LastImportAtUtc,
    RegistrationRefusal? Refusal,
    bool RegistrationIsSafe,
    string CoveAddress,
    IReadOnlyList<UnreachedAddress> Unreached);

/// <summary>
/// <c>Address</c> is the address given for Cove, without this extension's route. <c>Reason</c> can
/// be Whisparr's own words.
/// </summary>
public sealed record UnreachedAddress(string Address, string Reason);

/// <summary>
/// The only address Whisparr tests. Null or blank asks Cove to try the addresses it can find.
/// Anything from this extension's own route on is dropped, a secret included.
/// </summary>
public sealed record RegisterCallbackRequest(string? CallbackAddress);
