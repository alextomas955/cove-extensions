using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Identity;

namespace WhisparrSync.Contracts;

/// <summary>Why the scene surface cannot answer, or that it can.</summary>
/// <remarks>
/// The backend answers with a kind, and the sentence a user reads is chosen in the browser from it.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SceneRefusalKind
{
    /// <summary>Nothing was refused.</summary>
    None,

    /// <summary>No instance is configured, so nothing was asked.</summary>
    NoInstanceConnected,

    /// <summary>
    /// The account that asked holds no read over this scene, so nothing was sent for it.
    /// </summary>
    /// <remarks>
    /// Answered only by a selection's run, which acts elevated and so decides each scene against
    /// the account that started it.
    /// </remarks>
    CallerMayNotReachThisScene,

    /// <summary>
    /// The library holds no link for the scene the connected instance could be given.
    /// </summary>
    NoIdentityInThisNamespace,

    /// <summary>The library holds several conflicting links, each naming a different scene.</summary>
    /// <remarks>
    /// Held apart from a missing link because the two send a reader to different places: one link is
    /// missing and the other is a link on the scene's own page that does not belong there.
    /// </remarks>
    SeveralIdentitiesInThisNamespace,

    /// <summary>The instance was asked and no whole answer arrived.</summary>
    DidNotReachWhisparr,

    /// <summary>The instance answered, and would not do it.</summary>
    InstanceRefused,

    /// <summary>The instance answered with more than one read of it holds.</summary>
    AnswerTooLargeToRead,

    /// <summary>The instance offers no quality profile, so no add can be composed.</summary>
    /// <remarks>
    /// A stop taken before anything is sent. A profile id of zero would leave the scene monitored
    /// with nothing it can acquire under.
    /// </remarks>
    InstanceOffersNoQualityProfile,

    /// <summary>The instance offers no library root, so no add can be composed.</summary>
    /// <remarks>
    /// A stop taken before anything is sent. A fresh instance is exactly this case, and its add
    /// answers a conflict carrying a full stack trace.
    /// </remarks>
    InstanceOffersNoRootFolder,

    /// <summary>
    /// The library folder this scene's own files sit in is one the instance has agreed no spelling
    /// for, so no add can be composed.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="InstanceOffersNoRootFolder"/>, which is the instance offering no
    /// root at all. Here the instance offers one, and what is not known is where the instance sees
    /// the library folder. A person states that in the settings of this extension, not in Whisparr.
    /// </remarks>
    NoAgreedRootForThisEntity,

    /// <inheritdoc cref="MonitorRefusalKind.NoRootFolderInThisLibraryPath"/>
    NoRootFolderInThisLibraryPath,

    /// <inheritdoc cref="MonitorRefusalKind.ChosenQualityProfileGone"/>
    ChosenQualityProfileGone,

    /// <summary>The instance holds no entry for the scene, so there was nothing to act on.</summary>
    /// <remarks>
    /// A legitimate answer rather than a failure: the instance reported an absence instead of
    /// declining, which sends a reader somewhere different from every other value here.
    /// </remarks>
    WhisparrHasNoEntryForScene,

    /// <summary>The instance already holds an entry for the scene, so an add would add nothing.</summary>
    /// <remarks>
    /// Read off the instance's own row before the add is composed, so a second entry is never
    /// created. Not a failure: the state the reader wanted is the state the instance is already in.
    /// </remarks>
    WhisparrAlreadyHoldsThisScene,

    /// <summary>The instance holds the scene and is not looking for it, so nothing was sent.</summary>
    /// <remarks>
    /// Answered only within a selection's search, which covers the scenes the instance monitors so
    /// that its cost outside Cove stays bounded. A search on one scene is sent whatever its flag.
    /// Held apart from an absent entry.
    /// </remarks>
    WhisparrIsNotMonitoringThisScene,

    /// <summary>The scene is on the instance's exclusion list, so nothing was sent.</summary>
    /// <remarks>
    /// Answered for an add, a monitor and a search. The instance itself would act on all three, so
    /// the exclusion holds only because Cove refuses them.
    /// </remarks>
    SceneIsExcluded,

    /// <summary>The scene is not on the instance's exclusion list, so nothing was sent.</summary>
    /// <remarks>
    /// Answered for a remove exclusion. Not a failure: the scene is already in the state the reader
    /// asked for.
    /// </remarks>
    SceneIsNotExcluded,

    /// <summary>
    /// The scene is already on the instance's exclusion list and not monitored, so nothing was sent.
    /// </summary>
    /// <remarks>
    /// Answered for an exclude. Not a failure: the scene is already in the state the reader asked
    /// for. Held apart from <see cref="SceneIsExcluded"/>, which refuses a verb the exclusion stops.
    /// </remarks>
    SceneIsAlreadyExcluded,

    /// <summary>
    /// The instance already monitors the scene, or already does not, so nothing was sent.
    /// </summary>
    /// <remarks>
    /// Answered for a monitor and an unmonitor. Not a failure: the scene is already in the state the
    /// reader asked for.
    /// </remarks>
    SceneIsAlreadyInThatState,
}

/// <summary>What one selection of scenes is asked to do.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SceneBatchVerb
{
    /// <summary>Add each scene the instance holds no entry for.</summary>
    Add,

    /// <summary>Ask the instance to want each scene it holds.</summary>
    Monitor,

    /// <summary>Ask the instance to stop wanting each scene it holds.</summary>
    Unmonitor,

    /// <summary>Ask the instance to look for each scene it holds and monitors.</summary>
    Search,

    /// <summary>Stop the instance wanting each scene, and put it on the instance's own exclusion list.</summary>
    Exclude,

    /// <summary>Take each scene off the instance's own exclusion list.</summary>
    RemoveExclusion,
}

/// <summary>What a caller may say when it asks for a selection of scenes to be acted on.</summary>
/// <remarks>
/// Every member is nullable, so a body naming none is a refusal this product writes with a code the
/// browser can read rather than a bind failure whose shape it does not choose. <c>EntityType</c>
/// arrives in the spelling the host's bar passed. The verb decides which bound applies, and
/// <c>CoveIds</c> arrives with repeats and all.
/// </remarks>
public sealed record SceneBatchRequest(
    string? EntityType, SceneBatchVerb? Verb, int[]? CoveIds);

/// <summary>What one of the scene tab's own verbs produced.</summary>
/// <remarks>
/// It carries no state. The browser re-reads the scene's facts after every verb, so what a reader
/// sees is read off the instance rather than painted from what the browser asked for.
/// <para>
/// <c>SearchIsWithWhisparr</c> means the instance holds the search command, read back off it by the
/// command's own id. False beside no refusal, a search is one the instance accepted and that read
/// did not confirm. It says nothing about a download: no answer here reports a file, a release or a
/// queue.
/// </para>
/// <para>
/// <c>GoneQualityProfile</c> is the name of the chosen quality profile that the instance no longer
/// has. <c>LibraryPath</c> is the library path, as the instance sees it, that has no root folder of
/// the instance in it. Each is null beside every other refusal.
/// </para>
/// </remarks>
// JsonRequired says in the wire document that an answer always carries the member.
public sealed record SceneActionResult(
    SceneRefusalKind Refusal,
    bool SearchIsWithWhisparr,
    [property: JsonRequired] string? GoneQualityProfile = null,
    [property: JsonRequired] string? LibraryPath = null);

/// <summary>What the connected instance holds for one scene, as its own tab reads it.</summary>
/// <remarks>
/// Every named value is nullable, and the tab draws no row for a null.
/// <c>CutoffName</c> is the quality the profile stops taking better files at. It is null where the
/// profile does not allow upgrades, and where the profile resolves its own cutoff to nothing.
/// <c>ProfileReadDidNotComplete</c> says the profile read answered nothing while the scene read
/// succeeded, so the two profile-derived values are absent for a reason that is not about the scene.
/// <para>
/// <c>Source</c> is the metadata source the instance identifies scenes by. It is carried with a
/// refusal about the scene's own links, so the sentence can name the source a link is missing from,
/// and is null on every other answer.
/// </para>
/// <para>
/// <c>CoveFileNotInWhisparr</c> says the library holds a file for the scene while the instance
/// holds the scene's entry with no file. A monitored entry in that state is one the instance
/// downloads again.
/// </para>
/// <para>
/// <c>Download</c> is where the scene stands in the instance's queue, and null where the queue names
/// no stage for it, the instance holds no entry for it, or the queue did not answer.
/// </para>
/// <para>
/// <c>WhisparrUrl</c> is the scene's page in Whisparr's own web interface, and null where the
/// instance holds no entry for it.
/// </para>
/// </remarks>
public sealed record SceneDetailView(
    SceneRefusalKind Refusal,
    WhisparrEntityState State,
    string? QualityName,
    string? QualityProfileName,
    string? CutoffName,
    bool ProfileReadDidNotComplete,
    MetadataSource? Source,
    bool CoveFileNotInWhisparr,
    [property: JsonRequired] SceneDownload? Download = null,
    [property: JsonRequired] string? WhisparrUrl = null);

/// <summary>What starting the scene's file link produced.</summary>
/// <remarks>
/// <c>JobId</c> names the background run the press started, and is null where it was refused. The
/// run reads the scene's entry itself, so an instance holding no entry for the scene is reported
/// in the run's own line rather than here.
/// </remarks>
public sealed record SceneLinkEnqueued(string? JobId, SceneRefusalKind Refusal);
