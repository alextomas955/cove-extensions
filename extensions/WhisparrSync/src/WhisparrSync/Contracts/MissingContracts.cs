using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>What one scene's status is, as the catalogue surface reads it.</summary>
/// <remarks>
/// There is no excluded value. An excluded scene has left this set, so a state naming it here could
/// only describe a scene the surface does not carry.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingSceneState
{
    /// <summary>The connected instance holds no entry for the scene.</summary>
    NotAdded,

    /// <summary>The instance holds the scene and monitors it.</summary>
    Monitored,

    /// <summary>The instance holds the scene and does not monitor it.</summary>
    Unmonitored,

    /// <summary>No status could be established, so nothing about the instance is claimed.</summary>
    StatusUnknown,
}

/// <summary>What adding an entity for its catalogue turned out to be.</summary>
/// <remarks>
/// The backend answers with a kind, and the sentence a reader sees is a frontend constant.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingTrackOutcome
{
    /// <summary>The instance now holds the entity and is tracking its catalogue.</summary>
    Added,

    /// <summary>The library names no identifier the instance could be told about.</summary>
    NoIdentifier,

    /// <summary>
    /// The instance declares no quality profile or no library root, so no add could be composed.
    /// </summary>
    NoAddDefaults,

    /// <summary>
    /// The library root this entity's own files sit under is one the instance has agreed no
    /// spelling for, so no add could be composed for it.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="NoAddDefaults"/>, which is the instance declaring no profile or no
    /// root at all. Here what is unsettled is which of those roots holds this entity's files, which
    /// is a folder mapping rather than a Whisparr setting.
    /// </remarks>
    NoAgreedRootForThisEntity,

    /// <inheritdoc cref="MonitorRefusalKind.NoRootFolderInThisLibraryPath"/>
    NoRootFolderInThisLibraryPath,

    /// <inheritdoc cref="MonitorRefusalKind.ChosenQualityProfileGone"/>
    ChosenQualityProfileGone,

    /// <inheritdoc cref="MonitorRefusalKind.ChosenRootFolderGone"/>
    ChosenRootFolderGone,

    /// <summary>The add was sent and the instance refused it.</summary>
    Refused,

    /// <summary>
    /// Nothing was sent, or nothing whole arrived, so the add is not known to have taken.
    /// </summary>
    NotStarted,

    /// <summary>
    /// The instance accepted the change, and the read after it did not show it, so what the instance
    /// now holds is unknown.
    /// </summary>
    NotConfirmed,
}

/// <summary>What the add answered.</summary>
/// <remarks>
/// <c>GoneChoice</c> is the name of the chosen quality profile, or the path of the chosen root
/// folder, that the instance no longer has. <c>LibraryPath</c> is the library path, as the instance
/// sees it, that has no root folder of the instance in it. Each is null beside every other outcome.
/// </remarks>
public sealed record MissingTrackResult(
    MissingTrackOutcome Outcome, string? GoneChoice = null, string? LibraryPath = null);

/// <summary>What adding an entity is being asked to do with the catalogue it brings in.</summary>
/// <remarks>
/// The catalogue surface lists what the connected instance itself holds, so seeing an entity's
/// scenes and tracking them are one outcome rather than two. The two monitor members name
/// <see cref="MonitorScope"/>'s two scopes in this surface's own terms.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingEntryMode
{
    /// <summary>Add it for its catalogue alone, leaving every scene it brings in unmonitored.</summary>
    TrackOnly,

    /// <summary>Monitor it, covering what a later catalogue read adds.</summary>
    MonitorNewReleases,

    /// <summary>Monitor it, covering every scene the instance already lists.</summary>
    MonitorAllScenes,
}

/// <summary>What a caller may say when it asks for an entity to be added.</summary>
/// <remarks>
/// A mode and nothing else. There is no identifier member of any kind: the route names the Cove
/// entity, and the identifier the instance is given is read from the stored identity row on the
/// server.
/// <para>
/// The mode defaults to tracking alone, so a body naming none still reads as the gesture this route
/// has always carried out.
/// </para>
/// </remarks>
public sealed record MissingEntryRequest(MissingEntryMode Mode = MissingEntryMode.TrackOnly);

/// <summary>Which ways the connected instance can be asked to add one entity.</summary>
/// <remarks>
/// A mode the connection cannot carry out for this entity's kind is absent from <c>Modes</c> rather
/// than present and refused on press. An empty list is nothing connected, or a kind Whisparr keeps
/// no record of, which is a tag.
/// </remarks>
public sealed record MissingEntryOffer(IReadOnlyList<MissingEntryMode> Modes)
{
    /// <summary>No address and key are stored, so the entity can be added no way at all.</summary>
    public static MissingEntryOffer NotConfigured { get; } = new([]);
}

/// <summary>Why the whole catalogue surface cannot answer, or that it can.</summary>
/// <remarks>
/// Stated once above the grid. Why one card's verb did not take is a separate vocabulary,
/// <see cref="MissingSceneActionRefusal"/>. The backend answers with a kind, and the sentence a user
/// reads is a frontend constant, so nothing a provider or an instance said can reach the copy.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingRefusalKind
{
    /// <summary>Nothing was refused.</summary>
    None,

    /// <summary>No instance is configured, so no status could be read.</summary>
    NoInstanceConnected,

    /// <summary>The host names no metadata source the connected instance identifies scenes by.</summary>
    NoMetadataProviderConfigured,

    /// <summary>
    /// The entity carries no identifier the provider issued, so there is no catalogue to read.
    /// </summary>
    /// <remarks>
    /// One kind whether the library holds no identity row and the name lookup found nothing, or the
    /// lookup found several. Two exact matches leaves the choice to match order, so it counts as no
    /// identifier.
    /// </remarks>
    NoProviderIdForEntity,

    /// <summary>The provider was asked and no whole answer arrived.</summary>
    ProviderUnreachable,

    /// <summary>
    /// The connected instance holds no entry for this entity, so it lists no scenes under it.
    /// </summary>
    /// <remarks>
    /// Not an empty catalogue and not a fault: the instance has simply never been told about the
    /// entity. A reader clears it by adding the entity, which the surface offers.
    /// </remarks>
    EntityNotInWhisparr,

    /// <summary>The instance was asked for the entity's scenes and no whole answer arrived.</summary>
    /// <remarks>Clears on a retry, which the surface offers.</remarks>
    WhisparrCatalogueNotRead,

    /// <summary>
    /// The instance listed more scenes for the entity than one read holds, so none of them are
    /// shown.
    /// </summary>
    /// <remarks>A retry answers the same list, so the surface offers none.</remarks>
    WhisparrCatalogueTooLarge,

    /// <summary>
    /// The instance was asked which scenes it excludes and no whole answer arrived, so the list
    /// carries the scenes this reader excluded as well as the ones missing.
    /// </summary>
    /// <remarks>
    /// The one refusal answered beside a page rather than instead of one: the catalogue was read
    /// and only the subtraction was lost, so the list is still worth showing and the reader is told
    /// what is wrong with it. Clears on a retry, which the surface offers.
    /// </remarks>
    WhisparrExclusionsNotRead,
}

/// <summary>Why one card's verb did not take, or that it did.</summary>
/// <remarks>
/// Read beneath the card's own action row, so it is held apart from
/// <see cref="MissingRefusalKind"/>, which is about the grid and is stated once above it.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingSceneActionRefusal
{
    /// <summary>Nothing was refused.</summary>
    None,

    /// <summary>The instance was asked and no answer arrived.</summary>
    DidNotReachWhisparr,

    /// <summary>The instance answered, and would not do it.</summary>
    InstanceRefused,

    /// <summary>The instance answered with more than one read of it holds.</summary>
    AnswerTooLargeToRead,

    /// <summary>The instance offers no quality profile, so no add can be composed.</summary>
    InstanceOffersNoQualityProfile,

    /// <summary>The instance offers no library root, so no add can be composed.</summary>
    InstanceOffersNoRootFolder,

    /// <summary>
    /// The library folder this scene's own files sit in is one the instance has agreed no spelling
    /// for, so no add can be composed.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="InstanceOffersNoRootFolder"/>, which is the instance offering no
    /// root at all. Here what is unsettled is which of those roots holds this scene's files, which
    /// is a folder mapping rather than a Whisparr setting.
    /// </remarks>
    NoAgreedRootForThisEntity,

    /// <inheritdoc cref="MonitorRefusalKind.NoRootFolderInThisLibraryPath"/>
    NoRootFolderInThisLibraryPath,

    /// <inheritdoc cref="MonitorRefusalKind.ChosenQualityProfileGone"/>
    ChosenQualityProfileGone,

    /// <inheritdoc cref="MonitorRefusalKind.ChosenRootFolderGone"/>
    ChosenRootFolderGone,

    /// <summary>The instance holds no entry for the scene, so there was nothing to act on.</summary>
    /// <remarks>
    /// A legitimate answer rather than a failure: the instance reported an absence instead of
    /// declining, which sends a reader somewhere different from every other value here.
    /// </remarks>
    WhisparrHasNoEntryForScene,

    /// <summary>The scene is on the instance's exclusion list, so nothing was sent.</summary>
    SceneIsExcluded,

    /// <summary>
    /// The instance took the search command, and the read of that command did not confirm it.
    /// </summary>
    SearchNotConfirmed,
}

/// <summary>One performer named on a catalogue scene.</summary>
public sealed record MissingPerformerChip(string ProviderPerformerId, string Name);

/// <summary>One catalogue scene, with its status already derived.</summary>
/// <remarks>
/// The subtraction of what the library and the instance already hold runs on the server, so this
/// carries a finished card and the provider's own key never reaches the browser.
/// <para>
/// <c>SceneUrl</c> is composed by the source that answered, so the browser holds no address pattern
/// of its own, and is null where the source publishes no address.
/// </para>
/// <para>
/// <c>Download</c> is where the scene stands in the instance's queue, read when the page was, and
/// null where the queue names no stage for it or did not answer.
/// </para>
/// <para>
/// <c>WhisparrUrl</c> is the scene's page in Whisparr's own web interface, and null where the
/// instance lists the scene in the entity's catalogue without holding an entry for it.
/// </para>
/// </remarks>
public sealed record MissingCard(
    string ProviderSceneId,
    string Title,
    string? ReleaseDate,
    string? CoverUrl,
    string? SceneUrl,
    string? StudioName,
    string? Description,
    IReadOnlyList<MissingPerformerChip> Performers,
    IReadOnlyList<string> Tags,
    MissingSceneState State,
    SceneDownload? Download = null,
    string? WhisparrUrl = null);

/// <summary>One value a facet menu offers.</summary>
/// <remarks>
/// A performer's value is the performer's foreign id as the instance's scenes list it. A tag's value
/// is the tag's name.
/// </remarks>
public sealed record MissingFacetValue(string Value, string Label);

/// <summary>One facet menu, built from the scenes the tab lists as missing.</summary>
/// <remarks>
/// The values are every value those scenes carry. The page shown, the title search and a picked
/// value do not narrow them. A facet none of those scenes carries a value for is absent from this
/// list rather than present and empty. <c>ReportedValueCount</c> is how many values the menu carries.
/// </remarks>
public sealed record MissingFacetMenu(
    string Key,
    string Label,
    IReadOnlyList<MissingFacetValue> Values,
    int ReportedValueCount);

/// <summary>The entity's videos that carry no identifier from the source the instance uses.</summary>
/// <remarks>
/// No such video can be matched to a scene, so a scene the reader has can be listed as missing.
/// <c>SourceDomain</c> is the part every spelling of the source's address shares. A library can store
/// several of them, and Cove's own video filter compares by string.
/// </remarks>
public sealed record MissingUnmatchedVideos(int Count, int Total, string SourceDomain);

/// <summary>One page of an entity's catalogue, as the tab reads it.</summary>
/// <remarks>
/// Discloses no provider credential and no part of any response body: classified values and the
/// named ones a sentence needs.
/// <para>
/// <c>CatalogueSize</c> is how many scenes this page was drawn from: the instance's catalogue less
/// what the library holds and less what the reader excluded, narrowed by the search and the filters
/// in force. It is what a reader can page through, so the pager works out its pages from it.
/// </para>
/// <para>
/// <c>InstanceCatalogueCount</c> and <c>ProviderCatalogueCount</c> are the entity's whole
/// catalogue as each side counts it, before any subtraction, search or paging. The instance builds
/// its catalogue over the minutes after an entity is added, so while that runs it lists fewer
/// scenes than the provider counts. <c>ProviderCatalogueCount</c> is null where the provider
/// answered no figure, which is a different answer from a provider that lists nothing and counts
/// zero.
/// </para>
/// <para>
/// <c>ExcludedCount</c> is how many scenes the instance's exclusion list took out of the whole
/// catalogue, among the ones the library does not hold. <c>UnmatchedVideos</c> is null where every
/// video of the entity carries an identifier from the source, and where the page has no card.
/// </para>
/// <para>
/// <c>ProviderName</c> is carried on the page rather than held by the surface, because which source
/// answers is the connected instance's choice. It is null on a page refused before the instance said
/// which source it reads.
/// </para>
/// </remarks>
public sealed record MissingPageView(
    IReadOnlyList<MissingCard> Cards,
    int CatalogueSize,
    int InstanceCatalogueCount,
    int? ProviderCatalogueCount,
    int ExcludedCount,
    MissingUnmatchedVideos? UnmatchedVideos,
    MissingRefusalKind Refusal,
    IReadOnlyList<MissingFacetMenu> Facets,
    string? ProviderName);

/// <summary>How many scenes of one entity are missing, as the tab badge reads it.</summary>
/// <remarks>
/// The same figure the count line states, read through one call so the two cannot disagree.
/// </remarks>
/// <param name="Count">
/// Null where the figure could not be read, and where the instance lists only some of the entity's
/// scenes and is not reading in the rest. Null draws no badge at all, the host treating a non-number
/// as no measurement, and the reason is stated inside the tab where there is room for a sentence.
/// </param>
public sealed record MissingCountView(int? Count);

/// <summary>What one card's verb produced.</summary>
/// <remarks>
/// <c>GoneChoice</c> is the name of the chosen quality profile, or the path of the chosen root
/// folder, that the instance no longer has. <c>LibraryPath</c> is the library path, as the instance
/// sees it, that has no root folder of the instance in it. Each is null beside every other refusal.
/// </remarks>
public sealed record MissingSceneActionResult(
    MissingSceneState State,
    MissingSceneActionRefusal Refusal,
    string? GoneChoice = null,
    string? LibraryPath = null);

/// <summary>Which way a selection of scenes is being marked.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingBulkVerb
{
    /// <summary>Monitor them, so the instance looks for what it does not hold.</summary>
    Monitor,

    /// <summary>Stop monitoring them. Nothing already downloaded is retracted.</summary>
    Unmonitor,

    /// <summary>
    /// Search for them. The instance looks for each one it holds an entry for on every indexer, and
    /// downloads what it finds. One command names every such scene.
    /// </summary>
    Search,
}

/// <summary>One selection of scenes, and what to do with it.</summary>
/// <remarks>
/// The identifiers are bound explicitly, which the single-entity requests in this product do not do.
/// The route names the Cove entity and cannot name which of a page's scenes were ticked, so there is
/// nothing on the server to read them from.
/// <para>
/// The verb defaults to monitoring, so a body from a browser that names none still reads as the
/// gesture this route has always carried out.
/// </para>
/// </remarks>
public sealed record MissingBulkRequest(
    IReadOnlyList<string> ProviderSceneIds,
    MissingBulkVerb Verb = MissingBulkVerb.Monitor);

/// <summary>What asking for a selection to be marked produced.</summary>
/// <remarks>
/// Exactly one of the two carries the answer: a refusal taken before anything was sent, or the id of
/// the run that was started. It carries no count, because what the run did is a line in the host's
/// job list rather than a number read before the run had offered anything.
/// </remarks>
public sealed record MissingBulkEnqueued(string? JobId, MissingRefusalKind Refusal);
