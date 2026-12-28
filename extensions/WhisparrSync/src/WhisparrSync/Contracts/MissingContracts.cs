using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingTrackOutcome
{
    Added,

    /// <summary>The add is not known to have taken, and the refusal says why.</summary>
    NotAdded,

    /// <summary>
    /// Whisparr accepted the change, and the read after it did not show it, so what Whisparr now
    /// holds is unknown.
    /// </summary>
    NotConfirmed,
}

/// <summary>
/// <c>JobId</c> is the job that monitors a performer's new releases once Whisparr lists its older
/// scenes. It is null for every other way.
/// </summary>
// JsonRequired says in the wire document that an answer always carries the member.
public sealed record MissingTrackResult(
    MissingTrackOutcome Outcome, Refusal Refusal, [property: JsonRequired] string? JobId = null);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingEntryMode
{
    /// <summary>
    /// Add it for its catalogue alone, leaving every scene it brings in unmonitored.
    /// </summary>
    TrackOnly,

    /// <summary>Monitor what a later catalogue read adds.</summary>
    MonitorNewReleases,

    /// <summary>Monitor every scene Whisparr already lists too.</summary>
    MonitorAllScenes,
}

/// <summary>The route names the entity. A body that names no mode is a bad request.</summary>
public sealed record MissingEntryRequest([property: JsonRequired] MissingEntryMode Mode);

/// <summary>
/// Why the whole tab cannot answer. Why one card's action did not take is a <see
/// cref="RefusalKind"/>.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingRefusalKind
{
    None,

    NoInstanceConnected,

    /// <summary>Cove names no metadata source that Whisparr identifies scenes by.</summary>
    NoMetadataProviderConfigured,

    /// <summary>
    /// The library holds no identifier for the entity, and the name lookup found none or found
    /// several.
    /// </summary>
    NoProviderIdForEntity,

    /// <summary>
    /// The library holds more than one identifier for the entity, so nothing says which catalogue
    /// to read.
    /// </summary>
    SeveralProviderIdsForEntity,

    ProviderUnreachable,

    ProviderRefusedKey,

    /// <summary>
    /// Whisparr has never been told about the entity, so it lists no scenes under it. Adding the
    /// entity clears this.
    /// </summary>
    EntityNotInWhisparr,

    WhisparrCatalogueNotRead,

    /// <summary>
    /// Whisparr listed more scenes for the entity than one read holds. A retry answers the same.
    /// </summary>
    WhisparrCatalogueTooLarge,

    /// <summary>
    /// The only refusal that comes beside a page. The catalogue was read and the exclusion list was
    /// not, so the page also carries the scenes the user excluded.
    /// </summary>
    WhisparrExclusionsNotRead,

    /// <summary>
    /// The excluded scenes were asked for and the exclusion list was not read, so which they are is
    /// not known. The page is empty for that reason alone.
    /// </summary>
    WhisparrExcludedScenesNotRead,
}

public sealed record MissingPerformerChip(string ProviderPerformerId, string Name);

/// <summary>
/// <c>SceneUrl</c> is null where the source publishes no address. <c>Download</c> is null where the
/// queue names no stage for the scene or did not answer. <c>WhisparrUrl</c> is null where Whisparr
/// lists the scene without holding an entry for it. <c>NotReleasedYet</c> is a release date after
/// today, so a search cannot find the scene.
/// </summary>
public sealed record MissingCard(
    string ProviderSceneId,
    string Title,
    string? ReleaseDate,
    string? CoverUrl,
    string? SceneUrl,
    string? StudioName,
    string? Description,
    IReadOnlyList<MissingPerformerChip> Performers,
    WhisparrEntityState State,
    bool NotReleasedYet,
    [property: JsonRequired] SceneDownload? Download = null,
    [property: JsonRequired] string? WhisparrUrl = null);

/// <summary>
/// A performer's value is the performer's foreign id as Whisparr's scenes list it. A tag's value is
/// its name. A scene with no release date has no year.
/// </summary>
public sealed record MissingFacetValue(string Value, string Label);

/// <summary>
/// The values of every scene the tab lists as missing, or of every excluded one where those were
/// asked for. The page shown, the title search and a picked value do not narrow them. A facet with
/// no value is absent. The status facet offers the excluded scenes where there is at least one, and
/// the other two states where both are listed.
/// </summary>
public sealed record MissingFacetMenu(
    string Key,
    string Label,
    IReadOnlyList<MissingFacetValue> Values);

/// <summary>
/// The entity's videos with no identifier from the source Whisparr uses. A scene the user has can
/// then be listed as missing. <c>SourceDomain</c> is the part every spelling of the source's
/// address shares, because Cove's own video filter compares by string.
/// </summary>
public sealed record MissingUnmatchedVideos(int Count, int Total, string SourceDomain);

/// <summary>One page of an entity's catalogue, as the tab reads it.</summary>
/// <remarks>
/// <c>CatalogueSize</c> is how many scenes the pager pages through: Whisparr's catalogue less what
/// the library holds and what the user excluded, narrowed by the search and the filters. Under the
/// excluded status it is the excluded scenes in place of the ones left. <c>MonitoredCount</c> is how
/// many of them Whisparr monitors.
/// <para>
/// <c>InstanceCatalogueCount</c> and <c>ProviderCatalogueCount</c> are the entity's whole catalogue
/// as each side counts it. Whisparr builds its catalogue over the minutes after an entity is added,
/// so it lists fewer scenes than the provider until then. A scene the provider deleted and Whisparr
/// still lists is in neither figure. A null <c>ProviderCatalogueCount</c> is a provider that gave no
/// figure, not one that counts zero. <c>OnlyExcludedAreUnlisted</c> is true where Whisparr lists fewer
/// and every scene it leaves out is on its exclusion list, which it never adds. False also where that
/// was not worked out: it is read only for a catalogue of a few pages.
/// </para>
/// <para>
/// <c>ExcludedCount</c> covers the whole catalogue, less the scenes the library holds.
/// <c>UnmatchedVideos</c> is null where every video has an identifier, where the page has no card
/// and under the excluded status. <c>ProviderName</c> is null on a page refused before Whisparr said
/// which source it reads.
/// </para>
/// </remarks>
public sealed record MissingPageView(
    IReadOnlyList<MissingCard> Cards,
    int CatalogueSize,
    int MonitoredCount,
    int InstanceCatalogueCount,
    int? ProviderCatalogueCount,
    bool OnlyExcludedAreUnlisted,
    int ExcludedCount,
    MissingUnmatchedVideos? UnmatchedVideos,
    MissingRefusalKind Refusal,
    IReadOnlyList<MissingFacetMenu> Facets,
    string? ProviderName);

/// <summary>
/// The same figure as the tab's count line. Null where it could not be read, and where Whisparr
/// lists only some of the entity's scenes. Cove draws no badge for null.
/// </summary>
public sealed record MissingCountView(int? Count);

/// <summary>
/// <c>SearchIsWithWhisparr</c> is true once a search has been read back as accepted. False with no
/// refusal is a search Whisparr accepted without that confirmation. <c>OwnedCopy</c> is null beside
/// every refusal but <see cref="RefusalKind.LibraryMayHaveScene"/>, and there too where the account
/// may see none of the videos.
/// </summary>
public sealed record MissingSceneActionResult(
    WhisparrEntityState State,
    Refusal Refusal,
    bool SearchIsWithWhisparr,
    [property: JsonRequired] MissingOwnedCopy? OwnedCopy = null);

/// <summary>The first video with the scene's file fingerprint that the account may see.</summary>
public sealed record MissingOwnedCopy(int VideoId, string Title);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MissingBulkVerb
{
    Monitor,

    Unmonitor,

    /// <summary>
    /// One command names every ticked scene that Whisparr holds an entry for, and Whisparr
    /// downloads what it finds.
    /// </summary>
    Search,

    /// <summary>Stops monitoring each scene too.</summary>
    Exclude,

    RemoveExclusion,
}

/// <summary>
/// The scene identifiers come from the caller, because the server holds nothing to read the ticked
/// scenes of a page from. A body that names no verb is a bad request.
/// </summary>
public sealed record MissingBulkRequest(
    IReadOnlyList<string> ProviderSceneIds,
    [property: JsonRequired] MissingBulkVerb Verb);
