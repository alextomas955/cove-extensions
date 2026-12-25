using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Contracts;

/// <summary>One part of the setup every Whisparr-changing action needs.</summary>
/// <remarks>The members are in the order the checks run and the checklist lists them.</remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupCheckKind
{
    /// <summary>An address and key are stored, and a Whisparr v5 instance accepts the key.</summary>
    Connection,

    /// <summary>The instance's scene metadata source reads as StashDB or ThePornDB.</summary>
    MetadataSource,

    /// <summary>Cove has a metadata server, with an API key, for the instance's metadata source.</summary>
    /// <remarks>Warns rather than fails: nothing sent to Whisparr depends on it.</remarks>
    MetadataServer,

    /// <summary>Every root folder the instance declares is one of Cove's library paths.</summary>
    RootFolders,

    /// <summary>The instance moves no file on its own, and does not name files beside Renamer.</summary>
    /// <remarks>
    /// Fails on the setting that moves files. Warns on the settings that name them, and only while
    /// the Renamer extension is active.
    /// </remarks>
    Renaming,

    /// <summary>The instance links imported files rather than copying them.</summary>
    HardLinks,

    /// <summary>Cove can make a folder, write a file and give it a second name in a library path.</summary>
    LibraryWritable,

    /// <summary>The instance holds this extension's import callback.</summary>
    Callback,

    /// <summary>The instance's Monitor New Items setting is on.</summary>
    /// <remarks>Warns rather than fails: nothing sent to Whisparr depends on it.</remarks>
    MonitorNewItems,
}

/// <summary>What one check came to.</summary>
/// <remarks>
/// <see cref="NotRun"/> is a check that depends on an earlier one that failed, so nothing it would
/// read could be asked. <see cref="Warning"/> is a check that did not pass and blocks nothing.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupCheckState
{
    Passed,
    Failed,
    NotRun,
    Warning,
}

/// <summary>Why one check failed or warned.</summary>
/// <remarks>
/// Each member belongs to one <see cref="SetupCheckKind"/>. A setting a blocking check depends on
/// fails that check when the instance did not answer for it: acting on a setting nobody read is how
/// a silent full copy happens. A reason that only warns says so.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupFailureReason
{
    /// <summary>No address, or no key, is stored.</summary>
    NotConfigured,

    /// <summary>Nothing answered at the stored address.</summary>
    Unreachable,

    /// <summary>The instance turned the stored key down.</summary>
    KeyRejected,

    /// <summary>Something answered that is not the Whisparr API.</summary>
    NotWhisparr,

    /// <summary>The instance is not Whisparr v5, or is another application.</summary>
    VersionNotManaged,

    /// <summary>The metadata source could not be read, or is neither StashDB nor ThePornDB.</summary>
    SourceUnread,

    /// <summary>The instance's root folder list could not be read.</summary>
    RootsUnreadable,

    /// <summary>The instance declares no root folder.</summary>
    NoRootFolders,

    /// <summary>No Cove library path agrees with this root folder.</summary>
    RootNotInCoveLibrary,

    /// <summary>The instance moves the files it holds to folders of its own on each refresh.</summary>
    RenameFoldersOn,

    /// <summary>The instance's automatic folder rename setting could not be read.</summary>
    RenameFoldersUnreadable,

    /// <summary>The instance names the files it downloads, and so does Renamer. Warns.</summary>
    RenamingOn,

    /// <summary>
    /// The instance's naming settings could not be read, and Renamer is active. Warns.
    /// </summary>
    RenamingUnreadable,

    /// <summary>The instance copies imported files rather than linking them.</summary>
    HardLinksOff,

    /// <summary>The instance's hard-link setting could not be read.</summary>
    HardLinksUnreadable,

    /// <summary>Cove could not make its folder, or write the file in it, under this library path.</summary>
    NotWritable,

    /// <summary>The filesystem gave Cove no second name for a file under this library path.</summary>
    LinkRefused,

    /// <summary>The instance holds no import callback for this extension.</summary>
    NotRegistered,

    /// <summary>The instance's connection list could not be read.</summary>
    RegistrationUnreadable,

    /// <summary>
    /// Cove has no metadata server with an API key for the instance's metadata source. Warns.
    /// </summary>
    NoMetadataServer,

    /// <summary>The instance adds the new scenes it finds unmonitored. Warns.</summary>
    MonitorNewItemsOff,

    /// <summary>The instance's Monitor New Items setting could not be read. Warns.</summary>
    MonitorNewItemsUnreadable,
}

/// <summary>One line of the setup checklist.</summary>
/// <remarks>
/// <c>Subject</c> names the root folder or library path the line is about, and is null for a check
/// about the instance as a whole. <c>Reason</c> is null unless <c>State</c> is failed or warning.
/// <c>Agreement</c> carries why a root folder agreed with no library path, where a library path's
/// probe established it, and is null otherwise.
/// </remarks>
public sealed record SetupCheckItem(
    SetupCheckKind Kind,
    SetupCheckState State,
    string? Subject,
    SetupFailureReason? Reason,
    FolderAgreementRefusal? Agreement);

/// <summary>Whether Whisparr Sync is set up well enough to change Whisparr, and every check behind it.</summary>
/// <remarks>
/// <c>Ready</c> is true only where every item passed or warned. The items hold one line per root folder the
/// instance declares and one per Cove library path, both created by hand, so the list does not grow
/// with the library. <c>MaxSearched</c> is how many scenes one selection may search for, and
/// <c>MaxSelected</c> how many entities any other action on a selection may name, so the selection
/// panel can state the limit before a press.
/// </remarks>
public sealed record SetupCheckView(
    bool Ready,
    DateTimeOffset CheckedAtUtc,
    IReadOnlyList<SetupCheckItem> Items,
    WhisparrRenamingView Renaming,
    int MaxSelected,
    int MaxSearched);

/// <summary>What Cove did about Whisparr's own file naming, and whether the person has seen it.</summary>
/// <remarks>
/// <c>RenamerActive</c> is null where Cove could not say. While it is true, the settings named here
/// were turned off for Renamer. Once it is not, the person may turn the movie and scene settings back
/// on or leave them off, and a change they acknowledged earlier reads as not acknowledged so that it
/// is offered. The folder setting is not offered, because setup fails while it is on.
/// </remarks>
public sealed record WhisparrRenamingView(
    bool? RenamerActive,
    bool RenameMoviesTurnedOff,
    bool RenameScenesTurnedOff,
    bool RenameFoldersTurnedOff,
    bool Acknowledged)
{
    // A setting the instance states as on is left out, so a record the person has made moot is not
    // offered before the next write clears it.
    internal static WhisparrRenamingView From(
        bool? renamerActive, RenamingTurnedOff? recorded, string? naming, bool foldersOn)
    {
        var standing = recorded?.StillOff(RenamingFlags.In(naming), foldersOn);
        return new WhisparrRenamingView(
            renamerActive,
            standing is { Movies: true },
            standing is { Scenes: true },
            standing is { Folders: true },
            standing is { Acknowledged: true } && renamerActive is true);
    }
}

/// <summary>What the person decided about the rename settings Cove turned off.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RenamingAction
{
    /// <summary>The person has seen which settings Cove turned off. Changes nothing else.</summary>
    Acknowledge,

    /// <summary>Leave the settings off for good, once Renamer is not active.</summary>
    LeaveOff,

    /// <summary>Turn on again the movie and scene settings Cove turned off, and no other.</summary>
    TurnBackOn,
}

/// <summary>What came of a <see cref="RenamingAction"/>.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RenamingActionOutcome
{
    Done,

    /// <summary>Renamer is active, so the settings stay off and Cove keeps its record of them.</summary>
    RenamerActive,

    /// <summary>
    /// Cove has no record of a movie or scene setting it turned off, so nothing was sent. The person
    /// decided in another window, or connected another Whisparr.
    /// </summary>
    NothingTurnedOff,

    /// <summary>
    /// Whisparr is not connected, or gave no answer that says whether it took the change.
    /// </summary>
    NotAnswered,

    /// <summary>Whisparr answered and did not take the change.</summary>
    Refused,
}

public sealed record RenamingActionRequest(RenamingAction Action);

/// <summary>The outcome, and what Cove records about Whisparr's naming after it.</summary>
public sealed record RenamingActionResult(
    RenamingActionOutcome Outcome, WhisparrRenamingView Renaming);

/// <summary>A Whisparr setting that fails a setup check and that Cove can change.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SetupSetting
{
    /// <summary>The automatic rename of folders and files, which setup needs off.</summary>
    RenameFolders,

    /// <summary>Hard links instead of copies, which setup needs on.</summary>
    HardLinks,
}

/// <summary>What came of one change to a Whisparr setting.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SettingChangeOutcome
{
    Done,

    /// <summary>
    /// Whisparr is not connected, or gave no answer that says whether it took the change.
    /// </summary>
    NotAnswered,

    /// <summary>Whisparr answered and did not take the change.</summary>
    Refused,
}

public sealed record SetupSettingRequest(SetupSetting Setting);

public sealed record SetupSettingResult(SettingChangeOutcome Outcome);
