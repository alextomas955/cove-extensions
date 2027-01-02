using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;

namespace WhisparrSync.Contracts;

/// <summary>
/// <c>LastReachableAtUtc</c> is when a connection test last found a Whisparr at the stored address
/// that took the key.
/// </summary>
public sealed record WhisparrSyncConnectionSettingsView(
    string Address,
    bool KeyIsSet,
    string? RecordedVersion,
    DateTimeOffset? LastReachableAtUtc);

/// <summary>
/// No member of this type or of the types it carries can hold the API key, so a mistake in filling
/// it cannot disclose one.
/// </summary>
/// <remarks>
/// <c>UpgradeBehavior</c> is what a delivery that names a different file does to the item.
/// <c>DeletedFileBehavior</c> is what Whisparr is told when the file of a scene is deleted in Cove.
/// <c>NewVideoBehavior</c> is what Cove does with a new video that got its ID.
/// <c>WebAddress</c> is where a browser opens Whisparr, and blank where the links use the
/// connection's address. A null <c>QualityProfile</c> is no choice: an add then takes the default.
/// The view does not say whether Whisparr still has the chosen profile.
/// </remarks>
public sealed record WhisparrSyncSettingsView(
    WhisparrSyncConnectionSettingsView Connection,
    UpgradeBehavior UpgradeBehavior,
    DeletedFileBehavior DeletedFileBehavior,
    string WebAddress,
    NewVideoBehavior NewVideoBehavior,
    PerformersInWhisparr PerformersInWhisparr,
    QualityProfileChoice? QualityProfile);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum KeyWriteSignal
{
    /// <summary>
    /// Keep the stored key, except where the save changes the address, which removes it. An absent
    /// signal reads as this.
    /// </summary>
    Keep,

    /// <summary>Store the submitted key. A submitted blank still keeps the stored one.</summary>
    Replace,

    Clear,
}

/// <summary>
/// <c>ApiKey</c> is read only when <c>KeyWrite</c> is <see cref="KeyWriteSignal.Replace"/>.
/// </summary>
public sealed record WhisparrSyncConnectionSaveRequest(
    string? Address,
    KeyWriteSignal KeyWrite,
    string? ApiKey);

/// <summary>
/// A null member leaves its stored value alone. A blank <c>WebAddress</c> clears it, and so does a
/// <c>QualityProfile</c> whose id is below one.
/// </summary>
/// <remarks>
/// <c>QualityProfileAddress</c> is the address <see cref="QualityProfilesView"/> carried beside the
/// list the profile was chosen from. The profile is neither stored nor cleared where this save
/// leaves another address stored. A save that changes the address clears the stored profile.
/// </remarks>
public sealed record WhisparrSyncSettingsSaveRequest(
    WhisparrSyncConnectionSaveRequest? Connection,
    UpgradeBehavior? UpgradeBehavior = null,
    DeletedFileBehavior? DeletedFileBehavior = null,
    string? WebAddress = null,
    NewVideoBehavior? NewVideoBehavior = null,
    PerformersInWhisparr? PerformersInWhisparr = null,
    QualityProfileChoice? QualityProfile = null,
    string? QualityProfileAddress = null);

/// <summary>
/// <c>QualityProfileRefused</c> says that the profile was chosen from the list of another Whisparr
/// than the one now stored, so it was not taken. Everything else in the save is stored.
/// </summary>
public sealed record WhisparrSyncSettingsSaveResult(
    WhisparrSyncSettingsView Settings, bool QualityProfileRefused);
