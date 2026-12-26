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
/// <para>
/// <c>QualityProfile</c> and <c>RootFolder</c> are what the reader chose for the scenes, studios and
/// performers Cove adds. Null is no choice, and an add then takes the default that the read of
/// Whisparr's two lists names. Neither says whether Whisparr still has what was chosen.
/// <c>SeveralRootFolders</c> is whether Whisparr had more than one root folder when a setup check last
/// read them, and false until one has.
/// </para>
/// </remarks>
public sealed record WhisparrSyncSettingsView(
    WhisparrSyncConnectionSettingsView Connection,
    UpgradeBehavior UpgradeBehavior,
    string WebAddress,
    bool LinkAfterScan,
    PerformersInWhisparr PerformersInWhisparr,
    QualityProfileChoice? QualityProfile,
    string? RootFolder,
    bool SeveralRootFolders);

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
/// <c>LinkAfterScan</c>, <c>PerformersInWhisparr</c>, <c>QualityProfile</c> or <c>RootFolder</c>
/// leaves that value alone. A blank <c>WebAddress</c> or <c>RootFolder</c> clears it, and so does a
/// <c>QualityProfile</c> whose id is below one.
/// <para>
/// <c>AddChoicesAddress</c> is the address <see cref="AddChoicesView"/> carried beside the lists the
/// <c>QualityProfile</c> or the <c>RootFolder</c> was chosen from. Neither is stored or cleared where
/// this save leaves another address stored. A save that changes the address clears the stored ones.
/// </para>
/// </remarks>
public sealed record WhisparrSyncSettingsSaveRequest(
    WhisparrSyncConnectionSaveRequest? Connection,
    UpgradeBehavior? UpgradeBehavior = null,
    string? WebAddress = null,
    bool? LinkAfterScan = null,
    PerformersInWhisparr? PerformersInWhisparr = null,
    QualityProfileChoice? QualityProfile = null,
    string? RootFolder = null,
    string? AddChoicesAddress = null);

/// <summary>What one settings save left stored.</summary>
/// <remarks>
/// <c>AddChoicesRefused</c> says that the save's quality profile and root folder were not taken,
/// because they were chosen from the lists of another Whisparr than the one now stored. Everything
/// else in the save is stored.
/// </remarks>
public sealed record WhisparrSyncSettingsSaveResult(
    WhisparrSyncSettingsView Settings, bool AddChoicesRefused);
