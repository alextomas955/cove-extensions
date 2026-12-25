using System.Text.Json.Nodes;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

/// <summary>The one seam through which this extension talks to one Whisparr instance.</summary>
/// <remarks>
/// Narrow by design: no method takes a caller-supplied path and none takes an HTTP verb, so no call
/// site can compose a request of its own.
/// <para>
/// Two members can make the instance download: <see cref="SearchMonitoredAsync"/> and
/// <see cref="SearchScenesAsync"/>. No other member issues a search, and every add and refresh
/// composes its own acquisition-suppressing flags. The two search members are sent once and never
/// re-issued, because a second search is a second download.
/// </para>
/// <para>
/// An implementation is bound to one instance, so no member takes an address or a key and a read
/// cannot name a different instance from the write after it. Which instance that is comes from the
/// binding it was obtained for, not from this contract.
/// </para>
/// <para>
/// The status read is not here: a connection test runs it before any binding exists, so it lives on
/// the transport.
/// </para>
/// </remarks>
public interface IWhisparrClient
{
    /// <summary>Reads the notification schema, which declares what a connection can be told.</summary>
    /// <exception cref="HttpRequestException">The request produced no response.</exception>
    /// <exception cref="IOException">
    /// The response ended before the length it declared. A body is read out of the response stream
    /// rather than buffered inside the send, so a dropped connection raises this rather than
    /// <see cref="HttpRequestException"/>. Both mean no whole answer arrived, so a caller containing
    /// one contains the other.
    /// </exception>
    /// <exception cref="TaskCanceledException">The request outlived the bound on one attempt.</exception>
    Task<WhisparrResponse> ReadNotificationSchemaAsync(CancellationToken ct);

    /// <summary>Reads every notification the instance holds.</summary>
    /// <inheritdoc cref="ReadNotificationSchemaAsync" path="/exception"/>
    Task<WhisparrResponse> ListNotificationsAsync(CancellationToken ct);

    /// <summary>Reads the library roots the instance reports for itself.</summary>
    /// <remarks>
    /// The instance's own root folders are not carried on the import event it sends, so a consumer
    /// resolving a reported file path against its root has no other source for them.
    /// </remarks>
    Task<WhisparrResponse> ReadRootFoldersAsync(CancellationToken ct);

    /// <summary>Reads which metadata source the instance identifies scenes by.</summary>
    /// <remarks>
    /// An instance reads its scenes from exactly one source, and a scene's foreign id is the
    /// identifier that source issued. The answer says whether that choice is locked: until it is, the
    /// instance's owner can still change it.
    /// </remarks>
    Task<WhisparrResponse> ReadMetadataSourceAsync(CancellationToken ct);

    /// <summary>Reads the quality profiles the instance offers.</summary>
    /// <remarks>
    /// An add cannot be composed without one, and which profiles exist is the instance's own.
    /// </remarks>
    Task<WhisparrResponse> ReadQualityProfilesAsync(CancellationToken ct);

    /// <summary>
    /// Reads one page of the instance's import history, with each record's own metadata entity.
    /// </summary>
    /// <remarks>
    /// The newest-first order is asked for and not relied on: a caller reads the page's own order and
    /// refuses one it cannot walk. Pages count from one.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page"/> or <paramref name="pageSize"/> is below one.
    /// </exception>
    Task<WhisparrResponse> ReadHistoryAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>Reads the command <paramref name="commandId"/> names back off the instance.</summary>
    /// <remarks>
    /// Establishes that the instance holds the command and nothing about anything being downloaded.
    /// The identifier comes off the answer to the post rather than from a caller.
    /// </remarks>
    Task<WhisparrResponse> ReadCommandAsync(int commandId, CancellationToken ct);

    /// <summary>
    /// Whether the instance has a catalogue read queued or running for the
    /// <paramref name="kind"/> entity it numbers <paramref name="entityId"/>.
    /// </summary>
    /// <remarks>
    /// A read with no side effect: it lists the instance's commands and never posts a refresh. The
    /// list holds one row per scene while a catalogue read runs, so it is read as it arrives and each
    /// row is dropped before the next. A read naming every entity at once is not one for this
    /// entity. Null where the list did not arrive or could not be read, which claims nothing about
    /// what the instance is doing.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind the instance reads a catalogue for.
    /// </exception>
    Task<bool?> IsCatalogueReadPendingAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct);

    /// <summary>Creates one notification.</summary>
    /// <remarks>
    /// Never re-issued on a failure. The instance refuses a duplicate name, but that refusal cannot
    /// be told from a real one, so no second attempt is made.
    /// </remarks>
    Task<WhisparrResponse> CreateNotificationAsync(JsonNode body, CancellationToken ct);

    /// <summary>Replaces the notification with <paramref name="id"/>.</summary>
    /// <inheritdoc cref="CreateNotificationAsync" path="/remarks"/>
    Task<WhisparrResponse> UpdateNotificationAsync(int id, JsonNode body, CancellationToken ct);

    /// <summary>
    /// Asks the instance to send its test event to the notification <paramref name="body"/>
    /// describes. Nothing is saved.
    /// </summary>
    /// <remarks>
    /// The instance answers 2xx once the address took the event, 400 with a list of validation
    /// failures when the address answered with an error, and 500 with a message when it made no
    /// connection to the address.
    /// </remarks>
    Task<WhisparrResponse> TestNotificationAsync(JsonNode body, CancellationToken ct);

    /// <summary>Reads the studio <paramref name="foreignId"/> names.</summary>
    /// <remarks>
    /// Returns whatever the instance answered, a not-found included: whether the entity is held at
    /// all is the caller's to classify. The foreign id arrives already resolved from a stored
    /// identity row.
    /// </remarks>
    Task<WhisparrResponse> ReadStudioAsync(string foreignId, CancellationToken ct);

    /// <summary>Adds the studio <paramref name="foreignId"/> names, monitored at <paramref name="scope"/>.</summary>
    /// <remarks>
    /// Sent once and never re-issued: a second attempt after an answer that did not arrive would act
    /// twice. Every flag that suppresses acquisition is composed here rather than passed in, so no
    /// caller can leave one out.
    /// </remarks>
    Task<WhisparrResponse> AddMonitoredStudioAsync(
        string foreignId, MonitorScope scope, AddDefaults defaults, CancellationToken ct);

    /// <summary>Sets the monitored flag on the studio <paramref name="entityId"/> names.</summary>
    /// <remarks>
    /// Setting it true also sets whisparrMonitorNewItems true, so the instance wants what its
    /// catalogue sync brings in, and searchOnAdd false, so it searches for none of it. Every other
    /// field the instance holds for that studio is left unset, and an unset field is not applied.
    /// Setting the flag false governs what a later catalogue addition does and retracts nothing
    /// already wanted.
    /// </remarks>
    Task<WhisparrResponse> SetStudioMonitoredAsync(int entityId, bool monitored, CancellationToken ct);

    /// <summary>Monitors the studio <paramref name="entityId"/> names at <paramref name="scope"/>.</summary>
    /// <remarks>
    /// One write, never <see cref="SetStudioScopeAsync"/> followed by
    /// <see cref="SetStudioMonitoredAsync"/>: the instance can undo the second of two writes to the
    /// same studio sent in a row, and answers both as accepted.
    /// </remarks>
    Task<WhisparrResponse> MonitorStudioAtAsync(
        int entityId, MonitorScope scope, CancellationToken ct);

    /// <summary>Sets the monitor scope on the studio <paramref name="entityId"/> names.</summary>
    /// <remarks>
    /// The scope gates only what a later catalogue read adds. It does not mark or unmark a scene the
    /// instance already holds, in either direction.
    /// </remarks>
    Task<WhisparrResponse> SetStudioScopeAsync(
        int entityId, MonitorScope scope, CancellationToken ct);

    /// <summary>Reads the performer <paramref name="foreignId"/> names.</summary>
    /// <inheritdoc cref="ReadStudioAsync" path="/remarks"/>
    Task<WhisparrResponse> ReadPerformerAsync(string foreignId, CancellationToken ct);

    /// <summary>Adds the performer <paramref name="foreignId"/> names, monitored.</summary>
    /// <remarks>
    /// Takes no scope: this product sets no date gate on a performer, so a monitored performer covers
    /// the whole catalogue.
    /// <para>
    /// Sent once and never re-issued: a second attempt after an answer that did not arrive would act
    /// twice. Every flag that suppresses acquisition is composed here rather than passed in.
    /// </para>
    /// </remarks>
    Task<WhisparrResponse> AddMonitoredPerformerAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct);

    /// <summary>Sets the monitored flag on the performer <paramref name="entityId"/> names.</summary>
    /// <inheritdoc cref="SetStudioMonitoredAsync" path="/remarks"/>
    Task<WhisparrResponse> SetPerformerMonitoredAsync(
        int entityId, bool monitored, CancellationToken ct);

    /// <summary>Adds the scene <paramref name="foreignId"/> names to the instance's catalogue.</summary>
    /// <remarks>
    /// Non-acquiring: the add composes its own suppression flags. Sent once and never re-issued.
    /// <paramref name="monitored"/> is false for a scene the library already holds.
    /// </remarks>
    Task<WhisparrResponse> AddSceneAsync(
        string foreignId, bool monitored, AddDefaults defaults, CancellationToken ct);

    /// <summary>Asks the instance to re-read the catalogue of the entity <paramref name="entityId"/> names.</summary>
    /// <remarks>
    /// Pulls whatever the instance's own metadata provider lists for that entity. Names a catalogue
    /// rather than a release, so nothing is searched. Sent once, like every acting request.
    /// </remarks>
    Task<WhisparrResponse> RefreshCatalogueAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct);

    /// <summary>
    /// Moves the scene <paramref name="entityId"/> names to <paramref name="entityFolderPath"/>
    /// under <paramref name="rootFolderPath"/>, leaving its files where they are.
    /// </summary>
    /// <remarks>
    /// A null <paramref name="entityFolderPath"/> keeps the entity's own folder name and moves it
    /// under the new root, which is where an entity registered before this product built folders
    /// for entities sits.
    /// <para>
    /// No file is moved or copied: only where the instance records the entity changes. The request
    /// carries no transfer parameter at all, so adding that parameter is the edit that could move
    /// terabytes.
    /// </para>
    /// <para>
    /// The instance rewrites its own file record to the new folder without reading it, so it reports
    /// a file at a path that is absent until the folder is read again. This member issues that
    /// re-read as part of the same call, which is why the caller has to have built the new folder and
    /// its links before it calls.
    /// </para>
    /// </remarks>
    Task<WhisparrResponse> MoveEntityFolderAsync(
        int entityId, string rootFolderPath, string? entityFolderPath, CancellationToken ct);

    /// <summary>What the instance reports at <paramref name="directory"/>, files included.</summary>
    /// <remarks>
    /// A path the instance cannot open answers an empty listing rather than a failure, so the
    /// question has a definitive yes or no. <paramref name="directory"/> reaches the instance as a
    /// query value, as the directory itself whether or not its spelling carries a trailing
    /// separator, and can never change which route is issued.
    /// <para>
    /// An answer's row count grows with the directory, so a caller reads one directory at a time and
    /// reduces each answer rather than accumulating it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is blank.</exception>
    Task<WhisparrResponse> ReadInstanceFolderAsync(string directory, CancellationToken ct);

    /// <summary>What the instance reads out of the file at <paramref name="path"/>.</summary>
    /// <remarks>
    /// The quality and the languages an import must carry come from here rather than from anything
    /// composed locally. The instance opens the file and reads its picture size, so a file whose
    /// name states no quality is read by what it holds, as on the instance's own imports.
    /// <para>
    /// One file per call. The instance opens each file it is asked about and reads it, and a request
    /// covering several costs the sum of them, so one slow file would carry the rest of the request
    /// past the budget and lose their readings with it.
    /// </para>
    /// </remarks>
    Task<WhisparrResponse> ReadFileAsync(string path, CancellationToken ct);

    /// <summary>Every file the instance records under its scene <paramref name="entityId"/>.</summary>
    /// <remarks>
    /// The scene's own row names one file. An instance that imported a second file beside one still
    /// on disk records both, and the scene's row goes on naming the first.
    /// </remarks>
    Task<WhisparrResponse> ReadRecordedFilesAsync(int entityId, CancellationToken ct);

    /// <summary>Reads the instance's whole media management resource.</summary>
    /// <remarks>
    /// The setup check takes two settings from it. Attaching an owned file transfers no file data
    /// while the hard-link setting is on, and with it off every import mode duplicates the data. With
    /// the automatic folder rename on, the instance moves the attached files itself. Nothing is
    /// attached while either is wrong.
    /// </remarks>
    Task<WhisparrResponse> ReadMediaManagementAsync(CancellationToken ct);

    /// <summary>Reads the instance's whole naming resource.</summary>
    /// <remarks>
    /// These config routes replace what they are sent, so a write that does not carry the whole
    /// answer back resets every member it leaves out.
    /// </remarks>
    Task<WhisparrResponse> ReadNamingSettingsAsync(CancellationToken ct);

    /// <summary>
    /// Turns the rename settings <paramref name="members"/> names on or off, and changes nothing else
    /// in the naming resource.
    /// </summary>
    /// <remarks>
    /// The two settings decide the name of a file the instance downloads later. No file that exists
    /// is renamed or moved. The instance checks the whole resource on a write, so it can refuse one
    /// for a naming format it saved earlier and no longer accepts.
    /// </remarks>
    Task<WhisparrResponse> SetRenamingAsync(RenamingFlags members, bool enabled, CancellationToken ct);

    /// <summary>
    /// Turns the media management setting <paramref name="member"/> on or off, and changes nothing
    /// else in the media management resource.
    /// </summary>
    /// <remarks>
    /// The instance checks the whole resource on a write, so it can refuse one for another setting,
    /// such as a recycle bin folder that is gone.
    /// </remarks>
    Task<WhisparrResponse> SetMediaManagementAsync(string member, bool enabled, CancellationToken ct);

    /// <summary>Reads the instance's whole general settings resource.</summary>
    /// <remarks>
    /// A read, for the setup check's Monitor New Items reading. Like the naming resource, the route
    /// replaces what it is sent. Nothing writes this one back.
    /// </remarks>
    Task<WhisparrResponse> ReadHostSettingsAsync(CancellationToken ct);

    /// <summary>Attaches the files <paramref name="files"/> describes to what the instance holds.</summary>
    /// <remarks>
    /// Each row names the instance's own entry by id. Its quality and languages are what
    /// <see cref="ReadFileAsync"/> answered for that file, never composed: the instance refuses a row
    /// missing either. Sent once, like every acting request.
    /// </remarks>
    Task<WhisparrResponse> AttachOwnedFilesAsync(JsonNode files, CancellationToken ct);

    /// <summary>What the instance holds for the scene <paramref name="remoteId"/> names.</summary>
    /// <remarks>
    /// Answers zero rows or exactly one. The identifier travels as a single-valued query on the one
    /// key that narrows.
    /// </remarks>
    Task<WhisparrResponse> ReadSceneByRemoteIdAsync(string remoteId, CancellationToken ct);

    /// <summary>Which of <paramref name="providerSceneIds"/> the instance's user has excluded.</summary>
    /// <remarks>
    /// One request per call. The whole list is read as it arrives and each row is reduced to this
    /// question and dropped, so the answer is bounded by the caller's own set.
    /// <para>
    /// An answer that did not arrive, or could not be read, is answered as a reading that did not
    /// complete rather than as a list excluding nothing. A partial answer is the case that makes the
    /// distinction necessary: the rows before the connection dropped are accurate, and every scene
    /// after them would otherwise be reported as one nobody excluded.
    /// </para>
    /// </remarks>
    Task<SceneExclusionReading> ReduceExclusionsAsync(
        IReadOnlyCollection<string> providerSceneIds, CancellationToken ct);

    /// <summary>
    /// The identifier of the exclusion naming <paramref name="foreignId"/>, or that the list names
    /// none.
    /// </summary>
    /// <remarks>
    /// The removing route addresses an exclusion by the exclusion row's own identifier, while the
    /// reduce above answers scene identifiers.
    /// <para>
    /// One request, filtered by the instance to the rows naming the scene, so its cost does not grow
    /// with the list. The instance matches the identifier exactly, as its own exclusion check does.
    /// </para>
    /// <para>
    /// A read that did not complete is held apart from a list naming no exclusion: one claims nothing
    /// about the instance, the other is the instance stating an absence.
    /// </para>
    /// </remarks>
    Task<SceneExclusionLookup> FindSceneExclusionAsync(string foreignId, CancellationToken ct);

    /// <summary>
    /// Excludes the scene <paramref name="foreignId"/> names, under <paramref name="title"/> in the
    /// instance's exclusion list.
    /// </summary>
    /// <remarks>
    /// Governs what a later catalogue addition takes and retracts nothing the instance already
    /// holds. Sent once, like every acting request, and it issues no search. A blank title names the
    /// row by the identifier.
    /// </remarks>
    Task<WhisparrResponse> AddSceneExclusionAsync(
        string foreignId, string? title, CancellationToken ct);

    /// <summary>
    /// Turns the exclusion <paramref name="exclusionId"/> names, which the instance made itself, into
    /// one a person made.
    /// </summary>
    /// <remarks>
    /// The instance takes no second exclusion for a scene, so the row it holds is updated. The scene
    /// stays excluded throughout.
    /// </remarks>
    Task<WhisparrResponse> TakeOverSceneExclusionAsync(
        int exclusionId, string foreignId, string? title, CancellationToken ct);

    /// <summary>Removes the exclusion <paramref name="exclusionId"/> names.</summary>
    /// <remarks>
    /// Addressed by the exclusion row's own identifier and not by the scene's foreign id, because
    /// that is what the removing route names. A caller reads the identifier off the instance's own
    /// exclusion list first.
    /// </remarks>
    Task<WhisparrResponse> RemoveSceneExclusionAsync(int exclusionId, CancellationToken ct);

    /// <summary>Reads which of <paramref name="foreignIds"/> the instance holds, and how.</summary>
    /// <remarks>
    /// Keyed by the identifiers asked about, in the caller's own spelling. An identifier with no key
    /// is the instance stating it holds none. The answer is bounded by the identifiers asked about
    /// and never by the instance's holdings, so a page of cards costs one request whatever the
    /// catalogue holds.
    /// <para>
    /// An empty input answers empty with no request. There is no row cap: a cap would stop part way
    /// and report the rest as absent, with nothing saying so.
    /// </para>
    /// </remarks>
    /// <exception cref="HttpRequestException">
    /// Nothing whole arrived, or the answer could not be read. Raised rather than answered as an
    /// empty set: an empty set reports every identifier asked about as one the instance holds none
    /// of, which is the opposite of the truth. It carries a status code only where the instance
    /// answered.
    /// </exception>
    Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldEntitiesAsync(
        WhisparrEntityKind kind, IReadOnlyList<string> foreignIds, CancellationToken ct);

    /// <summary>Reads which of the scenes <paramref name="foreignIds"/> names the instance holds, and how.</summary>
    /// <remarks>
    /// The file reading rides the same answer rather than a read per scene, whose cost would grow
    /// with the library. A caller counting its whole library asks one bounded batch at a time.
    /// </remarks>
    /// <inheritdoc cref="ReadHeldEntitiesAsync" path="/exception"/>
    Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldSceneCardsAsync(
        IReadOnlyList<string> foreignIds, CancellationToken ct);

    /// <summary>Where each of the scenes <paramref name="sceneIds"/> names stands in the instance's queue.</summary>
    /// <remarks>
    /// Keyed by the instance's own scene ids. An id with no key is a scene the queue names no stage
    /// for. One request, which the instance filters to the scenes asked about and answers as one
    /// page of at most <see cref="WhisparrInstance.QueueRowsRead"/> rows. A row past that page is not
    /// read, so the bound is set well above the scenes one surface shows.
    /// <para>
    /// An empty input answers empty with no request.
    /// </para>
    /// </remarks>
    /// <exception cref="HttpRequestException">
    /// Nothing whole arrived, or the answer could not be read. Raised rather than answered as an
    /// empty queue, which would state that nothing is downloading.
    /// </exception>
    Task<IReadOnlyDictionary<int, SceneDownload>> ReadDownloadsAsync(
        IReadOnlyList<int> sceneIds, CancellationToken ct);

    /// <summary>Reads the instance's own health check messages.</summary>
    Task<WhisparrResponse> ReadHealthAsync(CancellationToken ct);

    /// <summary>Reads the instance's queue counts, one object however long the queue is.</summary>
    Task<WhisparrResponse> ReadQueueStatusAsync(CancellationToken ct);

    /// <summary>The scenes the instance lists under <paramref name="foreignId"/>.</summary>
    /// <remarks>
    /// This is the catalogue the missing surface is composed from, so the metadata source is asked for
    /// no scene list at all: what the instance holds is what a reader is offered to act on.
    /// <para>
    /// One request per entity, never one per scene. The answer grows with the entity's catalogue rather
    /// than with the library, and the caller pages it.
    /// </para>
    /// </remarks>
    Task<WhisparrEntityCatalogue> ReadEntityCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct);

    /// <summary>Adds the studio <paramref name="foreignId"/> so its catalogue is tracked and wanted by nothing.</summary>
    /// <remarks>
    /// The surface that reads what a reader is missing needs the instance to list the entity's scenes,
    /// and an instance lists none for an entity it has never been told about. This add is what makes
    /// that list exist without asking for a single download.
    /// <para>
    /// Distinct from monitoring the entity, which is a request for its scenes. Nothing added this way is
    /// wanted, nothing is searched, and a reader monitors what they choose afterwards, one scene or a
    /// selection at a time.
    /// </para>
    /// </remarks>
    Task<WhisparrResponse> TrackStudioCatalogueAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct);

    /// <summary>Adds the performer <paramref name="foreignId"/> so their catalogue is tracked and wanted by nothing.</summary>
    /// <inheritdoc cref="TrackStudioCatalogueAsync" path="/remarks"/>
    Task<WhisparrResponse> TrackPerformerCatalogueAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct);

    /// <summary>
    /// Turns the studio <paramref name="entityId"/> names, which the instance already holds, into one
    /// whose catalogue is tracked and wanted by nothing.
    /// </summary>
    /// <remarks>
    /// The instance creates a studio by itself when one of its scenes is added, and reads in no other
    /// scene of it. A studio's date gate is cleared, so its older scenes are tracked too. The profile,
    /// root folder and tags are left alone, and the catalogue is read on the next refresh rather than
    /// by this write.
    /// </remarks>
    Task<WhisparrResponse> TrackHeldStudioAsync(int entityId, CancellationToken ct);

    /// <summary>
    /// Turns the performer <paramref name="entityId"/> names, which the instance already holds, into
    /// one whose catalogue is tracked and wanted by nothing.
    /// </summary>
    /// <inheritdoc cref="TrackHeldStudioAsync" path="/remarks"/>
    Task<WhisparrResponse> TrackHeldPerformerAsync(int entityId, CancellationToken ct);

    /// <summary>Makes each performer <paramref name="performerIds"/> names visible on the instance's lists.</summary>
    /// <remarks>
    /// One editor write that carries the ids and the visibility and nothing else, so each performer
    /// keeps its monitored flag, profile, folder and tags. An unmonitored performer stays
    /// unmonitored, so the instance wants none of its scenes. Each id is the instance's own, read off
    /// its row. Sent once, like every acting request.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="performerIds"/> is empty.</exception>
    Task<WhisparrResponse> ListPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct);

    /// <summary>Asks the instance to read each performer <paramref name="performerIds"/> names from its metadata source.</summary>
    /// <remarks>
    /// Fetches the photo and details. The instance reads no scene list for a performer it does not
    /// monitor, and the command searches for nothing. One command carries every id.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="performerIds"/> is empty.</exception>
    Task<WhisparrResponse> RefreshPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct);

    /// <summary>Sets only the monitored flag on the scene <paramref name="sceneId"/> names.</summary>
    /// <remarks>
    /// Every other field the instance holds for that scene is left unset, and an unset field is not
    /// applied. Setting the flag false retracts nothing already downloaded.
    /// <paramref name="sceneId"/> is the instance's own identifier for the scene, read off its row
    /// rather than taken from a browser.
    /// </remarks>
    Task<WhisparrResponse> SetSceneMonitoredAsync(
        int sceneId, bool monitored, CancellationToken ct);

    /// <summary>Asks the instance to look for the monitored catalogue of entities it holds.</summary>
    /// <remarks>
    /// Makes the instance download. One command carries every id, so each entity is searched once.
    /// Every id must be one the instance holds: the instance fails the whole command on the first id
    /// it does not hold.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="entityIds"/> is empty.</exception>
    Task<WhisparrResponse> SearchMonitoredAsync(
        WhisparrEntityKind kind, IReadOnlyList<int> entityIds, CancellationToken ct);

    /// <summary>Asks the instance to look for each scene <paramref name="sceneIds"/> names.</summary>
    /// <remarks>
    /// Makes the instance download. One command carries every id, so each scene is searched once.
    /// Each identifier is the instance's own scene id, not the provider's, and is read off the
    /// instance's row for the scene rather than taken from a browser.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sceneIds"/> is empty.</exception>
    Task<WhisparrResponse> SearchScenesAsync(IReadOnlyList<int> sceneIds, CancellationToken ct);
}
