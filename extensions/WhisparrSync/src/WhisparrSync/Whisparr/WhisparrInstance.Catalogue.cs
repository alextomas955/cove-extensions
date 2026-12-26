using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// What the instance holds, read back: the catalogue it tracks for an entity, the cards a page
// draws from it, and which of a batch it records a file for.
internal sealed partial class WhisparrInstance
{
    // How many scenes one works answer may list. A row can be a few bytes, so the byte bound alone
    // would still admit millions of projected scenes.
    internal const int MaxCatalogueScenes = 100_000;

    /// <summary>
    /// Adds the <paramref name="kind"/> entity <paramref name="foreignId"/> names, so its catalogue
    /// is tracked and wanted by nothing.
    /// </summary>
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
    public Task<WhisparrResponse> TrackCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, AddDefaults defaults, CancellationToken ct)
        => kind == WhisparrEntityKind.Studio
            ? GeneratedSendAsync(
                api => api.Api<WhisparrApi.IStudioApi>().PostStudioAsync(
                    WhisparrBodyProjector.TrackStudio(foreignId, defaults), ct))
            : GeneratedSendAsync(
                api => api.Api<WhisparrApi.IPerformerApi>().PostPerformerAsync(
                    WhisparrBodyProjector.TrackPerformer(foreignId, defaults), ct));

    /// <summary>
    /// Turns the <paramref name="kind"/> entity <paramref name="entityId"/> names, which the instance
    /// already holds, into one whose catalogue is tracked and wanted by nothing.
    /// </summary>
    /// <remarks>
    /// The instance creates a studio by itself when one of its scenes is added, and reads in no other
    /// scene of it. A studio's date gate is cleared, so its older scenes are tracked too. The profile,
    /// root folder and tags are left alone, and the catalogue is read on the next refresh rather than
    /// by this write.
    /// </remarks>
    public Task<WhisparrResponse> TrackHeldEntityAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => kind == WhisparrEntityKind.Studio
            ? GeneratedSendAsync(
                api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                    WhisparrBodyProjector.TrackHeldStudio(entityId), ct))
            : GeneratedSendAsync(
                api => api.Api<WhisparrApi.IPerformerEditorApi>().PutPerformerEditorAsync(
                    WhisparrBodyProjector.TrackHeldPerformer(entityId), ct));

    /// <summary>Makes each performer <paramref name="performerIds"/> names visible on the instance's lists.</summary>
    /// <remarks>
    /// One editor write that carries the ids and the visibility and nothing else, so each performer
    /// keeps its monitored flag, profile, folder and tags. An unmonitored performer stays
    /// unmonitored, so the instance wants none of its scenes. Each id is the instance's own, read off
    /// its row. Sent once, like every acting request.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="performerIds"/> is empty.</exception>
    // Sent under the library budget: the instance recounts each performer's scenes before it answers.
    public Task<WhisparrResponse> ListPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IPerformerEditorApi>().PutPerformerEditorAsync(
                WhisparrBodyProjector.ListPerformers(performerIds), ct),
            WhisparrTransport.LibraryReadTimeout);

    /// <summary>Asks the instance to read each performer <paramref name="performerIds"/> names from its metadata source.</summary>
    /// <remarks>
    /// Fetches the photo and details. The instance reads no scene list for a performer it does not
    /// monitor, and the command searches for nothing. One command carries every id.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="performerIds"/> is empty.</exception>
    public Task<WhisparrResponse> RefreshPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => GeneratedCommandAsync(WhisparrBodyProjector.RefreshPerformers(performerIds), ct);

    /// <summary>Adds the scene <paramref name="foreignId"/> names to the instance's catalogue.</summary>
    /// <remarks>
    /// Non-acquiring: the add composes its own suppression flags. Sent once and never re-issued.
    /// <paramref name="monitored"/> is false for a scene the library already holds.
    /// </remarks>
    public Task<WhisparrResponse> AddSceneAsync(
        string foreignId, bool monitored, AddDefaults defaults, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IMovieApi>().PostMovieAsync(
                WhisparrBodyProjector.AddScene(foreignId, monitored, defaults), ct));

    /// <summary>Asks the instance to re-read the catalogue of the entity <paramref name="entityId"/> names.</summary>
    /// <remarks>
    /// Pulls whatever the instance's own metadata provider lists for that entity. Names a catalogue
    /// rather than a release, so nothing is searched. Sent once, like every acting request.
    /// </remarks>
    public Task<WhisparrResponse> RefreshCatalogueAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => GeneratedCommandAsync(WhisparrBodyProjector.RefreshCatalogue(kind, entityId), ct);

    /// <summary>The scenes the instance lists under <paramref name="foreignId"/>.</summary>
    /// <remarks>
    /// This is the catalogue the missing surface is composed from, so the metadata source is asked for
    /// no scene list at all: what the instance holds is what a reader is offered to act on.
    /// <para>
    /// One request per entity, never one per scene. The answer grows with the entity's catalogue rather
    /// than with the library, and the caller pages it.
    /// </para>
    /// </remarks>
    // A works route answers only for an entity the instance holds, so a not-found there is absence,
    // not an empty catalogue.
    //
    // Streamed through the transport rather than read through the generated client, which buffers a
    // whole answer within the read bound: the route takes no paging, and a large studio's answer
    // passes that bound. Each row is projected and dropped before the next, so what is held is the
    // projected scenes alone. The bytes read and the scenes held each have their own bound, and an
    // answer past either is refused whole rather than listed in part. Re-issued once, as every read
    // is, when no whole answer arrived.
    public async Task<WhisparrEntityCatalogue> ReadEntityCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
    {
        var path = (kind == WhisparrEntityKind.Studio ? "api/v5/studio/" : "api/v5/performer/")
            + Uri.EscapeDataString(Named(foreignId))
            + "/works";

        for (var attempt = 1; attempt < WhisparrTransport.ReadAttempts; attempt++)
        {
            try
            {
                return await transport
                    .StreamAsync(
                        binding.BaseAddress,
                        binding.ApiKey,
                        path,
                        WhisparrTransport.LibraryReadTimeout,
                        ReadWorksAsync,
                        ct)
                    .ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is HttpRequestException or IOException)
            {
                // No whole answer arrived, which is the one failure a read may be re-issued after.
            }
        }

        return await transport
            .StreamAsync(
                binding.BaseAddress,
                binding.ApiKey,
                path,
                WhisparrTransport.LibraryReadTimeout,
                ReadWorksAsync,
                ct)
            .ConfigureAwait(false);
    }

    private async Task<WhisparrEntityCatalogue> ReadWorksAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.EntityNotHeld);
        }

        if (!response.IsSuccessStatusCode)
        {
            return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.NotReached);
        }

        var scenes = new List<WhisparrCatalogueScene>();
        var stream = new BoundedReadStream(
            await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
            WhisparrTransport.MaxWorksResponseBytes,
            (int)response.StatusCode);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                await foreach (var row in JsonSerializer
                    .DeserializeAsyncEnumerable<JsonNode>(stream, cancellationToken: ct)
                    .ConfigureAwait(false))
                {
                    if (CatalogueSceneProjector.Scene(row) is not { } scene)
                    {
                        continue;
                    }

                    if (scenes.Count == MaxCatalogueScenes)
                    {
                        throw new AnswerTooLargeException((int)response.StatusCode);
                    }

                    scenes.Add(scene);
                }
            }
            catch (JsonException failure)
            {
                // Not a list of rows at all, which establishes nothing about the catalogue.
                WhisparrSyncLog.SceneStatusReadContained(log, WhisparrSyncLog.Classify(failure));
                return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.NotReached);
            }
            catch (AnswerTooLargeException)
            {
                WhisparrSyncLog.CatalogueBeyondReadBound(
                    log,
                    binding.BaseAddress.Host,
                    WhisparrTransport.MaxWorksResponseBytes,
                    MaxCatalogueScenes);
                return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.TooLargeToRead);
            }
        }

        return WhisparrEntityCatalogue.Listing(scenes);
    }

    // Raises AnswerTooLargeException once more than maxBytes have been read. Not an IOException, so
    // the read is not re-issued: the same entity answers the same list again.
    private sealed class BoundedReadStream(Stream inner, long maxBytes, int statusCode) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
            => Counted(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer, CancellationToken cancellationToken = default)
            => Counted(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

        public override Task<int> ReadAsync(
            byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync().ConfigureAwait(false);
            await base.DisposeAsync().ConfigureAwait(false);
        }

        private int Counted(int read)
        {
            _read += read;
            return _read > maxBytes ? throw new AnswerTooLargeException(statusCode) : read;
        }
    }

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
    // One list route per kind, and neither answers for the other.
    public async Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldEntitiesAsync(
        WhisparrEntityKind kind, IReadOnlyList<string> foreignIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(foreignIds);

        if (foreignIds.Count == 0)
        {
            return new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        }

        List<string> wanted = [.. foreignIds];
        var answered = kind == WhisparrEntityKind.Studio
            ? await GeneratedReadAsync(
                    api => api.Api<WhisparrApi.IStudioApi>().PostStudioListAsync(wanted, ct))
                .ConfigureAwait(false)
            : await GeneratedReadAsync(
                    api => api.Api<WhisparrApi.IPerformerApi>().PostPerformerListAsync(wanted, ct))
                .ConfigureAwait(false);

        return HeldIn(answered, foreignIds);
    }

    /// <summary>Reads which of the scenes <paramref name="foreignIds"/> names the instance holds, and how.</summary>
    /// <remarks>
    /// The file reading rides the same answer rather than a read per scene, whose cost would grow
    /// with the library. A caller counting its whole library asks one bounded batch at a time.
    /// </remarks>
    /// <inheritdoc cref="ReadHeldEntitiesAsync" path="/exception"/>
    public async Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldSceneCardsAsync(
        IReadOnlyList<string> foreignIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(foreignIds);

        if (foreignIds.Count == 0)
        {
            return new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        }

        List<string> wanted = [.. foreignIds];
        var answered = await GeneratedReadAsync(
                api => api.Api<WhisparrApi.IMovieApi>().PostMovieListAsync(wanted, ct))
            .ConfigureAwait(false);

        return HeldIn(answered, foreignIds);
    }

    // Raised rather than reduced to an empty set: a caller comparing its library against an empty
    // set would report every scene it asked about as one the instance does not hold. The status is
    // carried because a request that reached nothing raises the same type with none.
    private static IReadOnlyDictionary<string, WhisparrHeldCard> HeldIn(
        WhisparrResponse answered, IReadOnlyCollection<string> asked)
    {
        if (answered.Outcome() is not MonitorRefusalKind.None)
        {
            throw new HttpRequestException(
                "The instance did not answer what it holds for the cards asked about.",
                inner: null,
                (HttpStatusCode)answered.StatusCode);
        }

        return HeldCardProjector.ByForeignId(answered.Body, asked)
            ?? throw new HttpRequestException(
                "The instance's answer could not be read as the entries it holds.",
                inner: null,
                (HttpStatusCode)answered.StatusCode);
    }

    /// <summary>What the instance holds for the scene <paramref name="remoteId"/> names.</summary>
    /// <remarks>
    /// Answers zero rows or exactly one. The identifier travels as a single-valued query on the one
    /// key that narrows.
    /// </remarks>
    // The instance matches the stash id query against each row's foreign id, which is the identifier
    // in whichever source it reads, so the query names a scene in either source.
    public Task<WhisparrResponse> ReadSceneByRemoteIdAsync(string remoteId, CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMovieApi>().GetMovieAsync(
                stashId: Named(remoteId), cancellationToken: ct));
}
