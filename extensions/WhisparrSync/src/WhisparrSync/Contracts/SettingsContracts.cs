using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;

namespace WhisparrSync.Contracts;

/// <summary>The stored connection, as the settings page reads it.</summary>
/// <remarks>
/// <c>RecordedVersion</c> is the version string a successful test read, character for character.
/// <c>LastReachableAtUtc</c> is when the instance last answered a connection test of the stored
/// address, including one that turned the key down.
/// </remarks>
public sealed record WhisparrSyncConnectionSettingsView(
    string Address,
    bool KeyIsSet,
    string? RecordedVersion,
    DateTimeOffset? LastReachableAtUtc);

/// <summary>Everything the settings page reads about the stored connection.</summary>
/// <remarks>
/// Discloses no API key, and cannot: no member of this type or of the types it carries can hold one.
/// That is a property of the shape rather than of the code that fills it, so a projection that read a
/// stored key would have nowhere to put it.
/// <para>
/// <c>UpgradeBehavior</c> is what a redelivery naming a different file does to the item.
/// <c>WebAddress</c> is where a browser opens Whisparr's web interface, and blank where the links
/// use the connection's own address.
/// <c>LinkAfterScan</c> is whether the files each Cove library scan adds are linked to Whisparr.
/// <c>PerformersInWhisparr</c> is which performers Cove lists in Whisparr.
/// </para>
/// </remarks>
public sealed record WhisparrSyncSettingsView(
    WhisparrSyncConnectionSettingsView Connection,
    UpgradeBehavior UpgradeBehavior,
    string WebAddress,
    bool LinkAfterScan,
    PerformersInWhisparr PerformersInWhisparr);

/// <summary>What one save says about the API key.</summary>
/// <remarks>
/// Three signals, because a form that submitted no key and a form asking for the stored key to be
/// removed are different requests. Encoding the difference as "a blank means keep" would make it a
/// convention nothing enforces.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum KeyWriteSignal
{
    /// <summary>
    /// Leave the stored key as it is, or remove it where the save changes the address. The value an
    /// absent signal takes.
    /// </summary>
    Keep,

    /// <summary>Store the submitted key. A submitted blank still keeps the stored key.</summary>
    Replace,

    /// <summary>Remove the stored key.</summary>
    Clear,
}

/// <summary>The connection half of a settings save.</summary>
/// <remarks>
/// <c>ApiKey</c> is read only when <c>KeyWrite</c> is <see cref="KeyWriteSignal.Replace"/>.
/// </remarks>
public sealed record WhisparrSyncConnectionSaveRequest(
    string? Address,
    KeyWriteSignal KeyWrite,
    string? ApiKey);

/// <summary>One settings save.</summary>
/// <remarks>
/// The key travels in and never back out: nothing on the response side has a member that could
/// carry it. A null <c>Connection</c>, <c>UpgradeBehavior</c>, <c>WebAddress</c>,
/// <c>LinkAfterScan</c> or <c>PerformersInWhisparr</c> leaves that value alone, and a blank
/// <c>WebAddress</c> clears it.
/// </remarks>
public sealed record WhisparrSyncSettingsSaveRequest(
    WhisparrSyncConnectionSaveRequest? Connection,
    UpgradeBehavior? UpgradeBehavior = null,
    string? WebAddress = null,
    bool? LinkAfterScan = null,
    PerformersInWhisparr? PerformersInWhisparr = null);
