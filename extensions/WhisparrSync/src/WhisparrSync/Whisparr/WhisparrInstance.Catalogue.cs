using System.Net;
using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// What the instance holds, read back: the catalogue it tracks for an entity, the cards a page
// draws from it, and which of a batch it records a file for.
internal sealed partial class WhisparrInstance
{
    // What a read of the works of one studio or performer is about.
    internal const string EntityScenes = "the scenes of a studio or performer";

    // How many scenes one works answer may list. A row can be a few bytes, so the byte bound alone
    // would still admit millions of projected scenes.
    internal const int MaxCatalogueScenes = 100_000;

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
    public Task<WhisparrEntityCatalogue> ReadEntityCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
    {
        var route = kind switch
        {
            WhisparrEntityKind.Studio => "studio",
            WhisparrEntityKind.Performer => "performer",
            _ => throw NoRouteFor(kind),
        };
        var path = $"api/v5/{route}/{Uri.EscapeDataString(Named(foreignId))}/works";

        return WhisparrTransport.ReadAsync(() => transport.StreamAsync(
            binding,
            path,
            WhisparrTransport.LibraryReadTimeout,
            ReadWorksAsync,
            ct));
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
            NoUsableAnswer(EntityScenes, $"answered {(int)response.StatusCode}");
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
                await foreach (var row in WhisparrPayloadReader.RowsIn(stream, ct).ConfigureAwait(false))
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
                NoUsableAnswer(EntityScenes, WhisparrSyncLog.Classify(failure));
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
        if (foreignIds.Count == 0)
        {
            return new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        }

        List<string> wanted = [.. foreignIds];
        var answered = await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedReadAsync(
                (WhisparrApi.StudioApi api) => api.PostStudioListAsync(wanted, ct)),
            WhisparrEntityKind.Performer => GeneratedReadAsync(
                (WhisparrApi.PerformerApi api) => api.PostPerformerListAsync(wanted, ct)),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);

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
        if (foreignIds.Count == 0)
        {
            return new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        }

        List<string> wanted = [.. foreignIds];
        var answered = await GeneratedReadAsync(
                (WhisparrApi.MovieApi api) => api.PostMovieListAsync(wanted, ct))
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
            (WhisparrApi.MovieApi api) => api.GetMovieAsync(
                stashId: Named(remoteId), cancellationToken: ct));
}
