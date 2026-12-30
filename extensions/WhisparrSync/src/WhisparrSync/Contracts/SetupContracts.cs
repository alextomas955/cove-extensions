using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Contracts;

/// <summary>The members are in the order the checks run and the checklist lists them.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupCheckKind
{
    /// <summary>An address and key are stored, and a Whisparr v5 accepts the key.</summary>
    Connection,

    /// <summary>Whisparr's scene metadata source reads as StashDB or ThePornDB.</summary>
    MetadataSource,

    /// <summary>
    /// Cove has a metadata server, with an API key, for Whisparr's metadata source. Warns rather
    /// than fails: nothing sent to Whisparr depends on it.
    /// </summary>
    MetadataServer,

    /// <summary>Every root folder Whisparr declares is one of Cove's library paths.</summary>
    RootFolders,

    /// <summary>
    /// Fails on the setting that moves files. Warns on the settings that name them, and only while
    /// the Renamer extension is active.
    /// </summary>
    Renaming,

    /// <summary>Whisparr links imported files rather than copying them.</summary>
    HardLinks,

    /// <summary>
    /// Cove can make a folder, write a file and give it a second name in a library path.
    /// </summary>
    LibraryWritable,

    Callback,

    /// <summary>
    /// Whisparr's Monitor New Items setting is on. Warns rather than fails: nothing sent to
    /// Whisparr depends on it.
    /// </summary>
    MonitorNewItems,

    /// <summary>
    /// Whisparr searches for scenes by title. Warns rather than fails: a search by studio and date
    /// finds enough on some indexers.
    /// </summary>
    TitleSearch,
}

/// <summary>
/// <see cref="NotRun"/> depends on an earlier check that failed. <see cref="Warning"/> did not pass
/// and blocks nothing.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupCheckState
{
    Passed,
    Failed,
    NotRun,
    Warning,
}

/// <summary>
/// A blocking check also fails where its setting could not be read, because acting on an unread
/// setting can copy whole files instead of linking them.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupFailureReason
{
    NotConfigured,

    Unreachable,

    KeyRejected,

    NotWhisparr,

    /// <summary>Not Whisparr v5, or another application.</summary>
    VersionNotManaged,

    /// <summary>A Whisparr v5 build from before the oldest one this extension works with.</summary>
    VersionTooOld,

    /// <summary>
    /// The metadata source could not be read, or is neither StashDB nor ThePornDB.
    /// </summary>
    SourceUnread,

    RootsUnreadable,

    NoRootFolders,

    RootNotInCoveLibrary,

    /// <summary>Whisparr moves the files it holds to folders of its own on each refresh.</summary>
    RenameFoldersOn,

    RenameFoldersUnreadable,

    /// <summary>Whisparr names the files it downloads, and so does Renamer. Warns.</summary>
    RenamingOn,

    /// <summary>Renamer is active. Warns.</summary>
    RenamingUnreadable,

    /// <summary>Whisparr copies imported files.</summary>
    HardLinksOff,

    HardLinksUnreadable,

    /// <summary>
    /// Cove could not make its folder, or write the file in it, under this library path.
    /// </summary>
    NotWritable,

    /// <summary>
    /// The file system gave Cove no second name for a file under this library path.
    /// </summary>
    LinkRefused,

    /// <summary>
    /// The file system made a second name for a file under this library path, but does not report
    /// that both names are one file.
    /// </summary>
    LinkNotRecognized,

    NotRegistered,

    /// <summary>Whisparr's connection list could not be read.</summary>
    RegistrationUnreadable,

    /// <summary>Warns.</summary>
    NoMetadataServer,

    /// <summary>Whisparr adds the new scenes it finds unmonitored. Warns.</summary>
    MonitorNewItemsOff,

    /// <summary>Warns.</summary>
    MonitorNewItemsUnreadable,

    /// <summary>No search that Whisparr sends holds the title of the scene. Warns.</summary>
    TitleSearchOff,

    /// <summary>Warns.</summary>
    TitleSearchUnreadable,
}

/// <summary>
/// <c>Subject</c> is the root folder or library path the line is about, and null for a check about
/// Whisparr as a whole. <c>Agreement</c> is why a root folder agreed with no library path, where a
/// probe established it.
/// </summary>
public sealed record SetupCheckItem(
    SetupCheckKind Kind,
    SetupCheckState State,
    string? Subject,
    SetupFailureReason? Reason,
    FolderAgreementRefusal? Agreement);

/// <summary>
/// <c>Ready</c> is true where every item passed or warned. <c>MaxSearched</c> is how many scenes
/// one selection may search for, and <c>MaxSelected</c> how many entities any other action on a
/// selection may name. <c>Source</c> is the metadata source Whisparr uses, and null where it was not
/// read. <c>Version</c> is the version Whisparr answered with, and null where it gave none or the
/// caller may not configure the extension. <c>DownloadsPaused</c> is true while Cove holds a pause of
/// Whisparr's downloads. A search is then refused, and a scene that is monitored downloads only after
/// the pause.
/// </summary>
public sealed record SetupCheckView(
    bool Ready,
    DateTimeOffset CheckedAtUtc,
    IReadOnlyList<SetupCheckItem> Items,
    WhisparrRenamingView Renaming,
    int MaxSelected,
    int MaxSearched,
    MetadataSource? Source,
    string? Version,
    bool DownloadsPaused);

/// <summary>
/// While <c>RenamerActive</c> is true, the settings named here were turned off for Renamer. After
/// that the user may turn the movie and scene settings back on or leave them off, and a change they
/// acknowledged earlier reads as not acknowledged so that it is offered. The folder setting is not
/// offered, because setup fails while it is on.
/// </summary>
public sealed record WhisparrRenamingView(
    bool RenamerActive,
    bool RenameMoviesTurnedOff,
    bool RenameScenesTurnedOff,
    bool RenameFoldersTurnedOff,
    bool Acknowledged)
{
    // A setting that Whisparr states as on is left out, because the user already turned it back on.
    internal static WhisparrRenamingView From(
        bool renamerActive, RenamingTurnedOff? recorded, RenamingFlags? naming, bool foldersOn)
    {
        var standing = recorded?.StillOff(naming, foldersOn);
        return new WhisparrRenamingView(
            renamerActive,
            standing is { Movies: true },
            standing is { Scenes: true },
            standing is { Folders: true },
            standing is { Acknowledged: true } && renamerActive);
    }
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RenamingAction
{
    /// <summary>The user has seen which settings Cove turned off. Changes nothing else.</summary>
    Acknowledge,

    /// <summary>Leave the settings off for good, once Renamer is not active.</summary>
    LeaveOff,

    /// <summary>Turn on again the movie and scene settings Cove turned off, and no other.</summary>
    TurnBackOn,
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RenamingActionOutcome
{
    Done,

    /// <summary>
    /// Renamer is active, so the settings stay off and Cove keeps its record of them.
    /// </summary>
    RenamerActive,

    /// <summary>
    /// Cove has no record of a movie or scene setting it turned off, so nothing was sent. The user
    /// decided in another window, or connected another Whisparr.
    /// </summary>
    NothingTurnedOff,

    /// <summary>
    /// Whisparr is not connected, or gave no answer that says whether it took the change.
    /// </summary>
    NotAnswered,

    Refused,
}

public sealed record RenamingActionRequest([property: JsonRequired] RenamingAction Action);

/// <summary><c>Renaming</c> is read after the action.</summary>
public sealed record RenamingActionResult(
    RenamingActionOutcome Outcome, WhisparrRenamingView Renaming);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupSetting
{
    /// <summary>Setup needs this off.</summary>
    RenameFolders,

    /// <summary>Setup needs this on.</summary>
    HardLinks,

    /// <summary>Setup does not need this. Its check offers to turn it on.</summary>
    TitleSearch,
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SettingChangeOutcome
{
    Done,

    /// <summary>
    /// Whisparr is not connected, or gave no answer that says whether it took the change.
    /// </summary>
    NotAnswered,

    Refused,
}

public sealed record SetupSettingRequest([property: JsonRequired] SetupSetting Setting);

public sealed record SetupSettingResult(SettingChangeOutcome Outcome);
