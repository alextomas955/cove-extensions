using System.Diagnostics;
using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Contracts;

/// <summary>
/// Why nothing was done for a studio, a performer or a scene, each of which the names call an
/// entity. The browser words each kind, because Whisparr can answer a refused add with a full stack
/// trace.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RefusalKind
{
    None,

    NotConfigured,

    /// <summary>
    /// Decided against the account that asked, not the System principal the run works as.
    /// </summary>
    CallerMayNotReachThisEntity,

    /// <summary>
    /// The library holds no link for the entity from the metadata source Whisparr uses.
    /// </summary>
    NoIdentityInThisNamespace,

    /// <summary>
    /// The library holds several different identifiers for the entity from the metadata source
    /// Whisparr uses, so nothing says which one names it.
    /// </summary>
    SeveralIdentitiesInThisNamespace,

    NoQualityProfile,

    NoRootFolder,

    /// <summary>
    /// Whisparr has root folders, and where it sees this entity's library path is not known. The
    /// user enters that in this extension's settings, not in Whisparr.
    /// </summary>
    NoAgreedRootForThisEntity,

    /// <summary>
    /// Where Whisparr sees this entity's library path is known, and Whisparr has no root folder in
    /// it or around it.
    /// </summary>
    NoRootFolderInThisLibraryPath,

    /// <summary>
    /// Another profile is never used instead, because it can download the wrong quality.
    /// </summary>
    ChosenQualityProfileGone,

    /// <summary>No whole answer arrived.</summary>
    DidNotReachWhisparr,

    /// <summary>Whisparr answered, and would not do it. Its log holds the reason.</summary>
    InstanceRefused,

    /// <summary>The limit is this extension's own. Whisparr answered correctly.</summary>
    AnswerTooLargeToRead,

    /// <summary>Whisparr answered, and named no metadata source this extension reads.</summary>
    MetadataSourceNotRead,

    /// <summary>
    /// Read before anything was sent. After an accepted write the same absence is <see
    /// cref="InstanceDidNotReportTheChange"/>.
    /// </summary>
    InstanceHoldsNoSuchEntity,

    /// <summary>
    /// Whisparr was asked for the change, and the read after it does not show it, or Whisparr can still undo
    /// it. A change that waits for an import is not sent where the import does not end in time. Something can
    /// have changed.
    /// </summary>
    InstanceDidNotReportTheChange,

    /// <summary>
    /// Whisparr's settings hold no tag name for a start date, and Cove could not fill one in. Whisparr
    /// would put the scenes older than the date on its exclusion list, so no start date was set.
    /// </summary>
    StartDateHasNoTag,

    WhisparrHasNoEntryForScene,

    WhisparrAlreadyHoldsThisScene,

    /// <summary>
    /// Answered only by a selection's search, which covers only monitored scenes to bound its cost.
    /// A search for one scene is sent whatever its flag.
    /// </summary>
    WhisparrIsNotMonitoringThisScene,

    /// <summary>
    /// Whisparr would still add, monitor or search the scene, so the exclusion holds only because
    /// Cove refuses.
    /// </summary>
    SceneIsExcluded,

    SceneIsNotExcluded,

    /// <summary>Already excluded and not monitored, so an exclude had nothing to do.</summary>
    SceneIsAlreadyExcluded,

    SceneIsAlreadyInThatState,

    /// <summary>
    /// Whisparr has the scene without a file. Only a search for a better file is refused for it.
    /// </summary>
    WhisparrHasNoFileForScene,

    FileIsAtTheWantedQuality,

    /// <summary>
    /// Whisparr would refuse every release for a scene that already has a file, so a search could find
    /// nothing better.
    /// </summary>
    QualityProfileAllowsNoUpgrades,

    /// <summary>
    /// Cove holds a pause of Whisparr's downloads, so a search was not sent. Whisparr would end it as
    /// successful and ask no indexer.
    /// </summary>
    DownloadsPaused,

    /// <summary>
    /// A video of the library has the same file fingerprint and no identifier from the metadata
    /// source, so Whisparr could download the scene a second time. A press can ask to go on.
    /// </summary>
    LibraryMayHaveScene,

    /// <summary>The video is a feature movie, and nothing here acts on one.</summary>
    VideoIsMovie,
}

/// <summary>
/// <c>GoneQualityProfile</c> is the name of the chosen profile Whisparr no longer has.
/// <c>LibraryPath</c> is the path, as Whisparr sees it, that has no root folder in it. Each is null
/// beside every other kind.
/// </summary>
// JsonRequired says in the wire document that an answer always carries the member.
public readonly record struct Refusal(
    [property: JsonRequired] RefusalKind Kind,
    [property: JsonRequired] string? GoneQualityProfile = null,
    [property: JsonRequired] string? LibraryPath = null)
{
    public static implicit operator Refusal(RefusalKind kind) => new(kind);

    // None says only that a whole answer arrived. What is missing from it is for the caller to
    // find.
    internal static RefusalKind OfRead(WhisparrAnswer answer)
        => answer.Outcome switch
        {
            WhisparrOutcome.Accepted or WhisparrOutcome.Unreadable => RefusalKind.None,
            WhisparrOutcome.TooLarge => RefusalKind.AnswerTooLargeToRead,
            WhisparrOutcome.NoAnswer => RefusalKind.DidNotReachWhisparr,
            WhisparrOutcome.Refused or WhisparrOutcome.KeyRejected or WhisparrOutcome.Failed
                => RefusalKind.InstanceRefused,
            _ => throw new UnreachableException(),
        };

    // For a read whose answer could not be used, so it is never None.
    internal static RefusalKind OfUnusableRead(WhisparrAnswer answer)
        => OfRead(answer) is var refusal and not RefusalKind.None ? refusal : RefusalKind.InstanceRefused;

    internal static RefusalKind OfWrite(WhisparrAnswer answer)
        => answer.Taken ? RefusalKind.None : OfRead(answer);
}
