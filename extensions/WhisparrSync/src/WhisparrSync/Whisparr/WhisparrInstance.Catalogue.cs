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
    public Task<WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>>> ReadEntityCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
    {
        var route = kind switch
        {
            WhisparrEntityKind.Studio => "studio",
            WhisparrEntityKind.Performer => "performer",
            _ => throw NoRouteFor(kind),
        };
        var path = $"api/v5/{route}/{Uri.EscapeDataString(Named(foreignId))}/works";

        return ContainedAsync(
            () => WhisparrTransport.ReadAsync(() => transport.StreamAsync(
                binding,
                path,
                WhisparrTransport.LibraryReadTimeout,
                ReadWorksAsync,
                ct)),
            RequestLost(EntityScenes),
            ct);
    }

    private async Task<WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>>> ReadWorksAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        if (!response.IsSuccessStatusCode)
        {
            // A not-found is the instance stating that it holds no such entity.
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                RequestLost(EntityScenes)($"answered {status}");
            }

            return With(WhisparrAnswer.OutcomeOf(status));
        }

        var scenes = new List<WhisparrCatalogueScene>();
        var stream = new BoundedReadStream(
            await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false),
            WhisparrTransport.MaxWorksResponseBytes,
            status);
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
                        throw new AnswerTooLargeException(status);
                    }

                    scenes.Add(scene);
                }
            }
            catch (JsonException failure)
            {
                // Not a list of rows at all, which establishes nothing about the catalogue.
                RequestLost(EntityScenes)(WhisparrSyncLog.Classify(failure));
                return With(WhisparrOutcome.Unreadable);
            }
            catch (AnswerTooLargeException)
            {
                WhisparrSyncLog.CatalogueBeyondReadBound(
                    log,
                    binding.BaseAddress.Host,
                    WhisparrTransport.MaxWorksResponseBytes,
                    MaxCatalogueScenes);
                return With(WhisparrOutcome.TooLarge);
            }
        }

        return With(WhisparrOutcome.Accepted, scenes);

        WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>> With(
            WhisparrOutcome outcome, IReadOnlyList<WhisparrCatalogueScene>? listed = null)
            => new(outcome, status, listed);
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
    // One list route per kind, and neither answers for the other.
    public async Task<WhisparrAnswer<IReadOnlyDictionary<string, WhisparrHeldCard>>> ReadHeldEntitiesAsync(
        WhisparrEntityKind kind, IReadOnlyList<string> foreignIds, CancellationToken ct)
    {
        if (foreignIds.Count == 0)
        {
            return NoneAsked;
        }

        List<string> wanted = [.. foreignIds];
        var answered = await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedReadAsync(
                (WhisparrApi.StudioApi api) => api.PostStudioListAsync(wanted, ct), ct),
            WhisparrEntityKind.Performer => GeneratedReadAsync(
                (WhisparrApi.PerformerApi api) => api.PostPerformerListAsync(wanted, ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);

        return HeldIn(answered, foreignIds);
    }

    /// <summary>Reads which of the scenes <paramref name="foreignIds"/> names the instance holds, and how.</summary>
    /// <remarks>
    /// The file reading rides the same answer rather than a read per scene, whose cost would grow
    /// with the library. A caller counting its whole library asks one bounded batch at a time.
    /// </remarks>
    public async Task<WhisparrAnswer<IReadOnlyDictionary<string, WhisparrHeldCard>>> ReadHeldSceneCardsAsync(
        IReadOnlyList<string> foreignIds, CancellationToken ct)
    {
        if (foreignIds.Count == 0)
        {
            return NoneAsked;
        }

        List<string> wanted = [.. foreignIds];
        var answered = await GeneratedReadAsync(
                (WhisparrApi.MovieApi api) => api.PostMovieListAsync(wanted, ct), ct)
            .ConfigureAwait(false);

        return HeldIn(answered, foreignIds);
    }

    private static WhisparrAnswer<IReadOnlyDictionary<string, WhisparrHeldCard>> NoneAsked
        => new(
            WhisparrOutcome.Accepted, null, new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal));

    // No value rather than an empty set where the answer names no entries: a caller comparing its
    // library against an empty set would report every scene it asked about as one the instance does not
    // hold.
    private WhisparrAnswer<IReadOnlyDictionary<string, WhisparrHeldCard>> HeldIn(
        WhisparrAnswer<string> answered, IReadOnlyCollection<string> asked)
    {
        var held = answered.Read(body => HeldCardProjector.ByForeignId(body, asked));
        if (held is { StatusCode: { } status, Value: null })
        {
            RequestLost(Entities)($"answered {status} with no list it could read");
        }

        return held;
    }

    /// <summary>What the instance holds for the scene <paramref name="remoteId"/> names.</summary>
    /// <remarks>
    /// A scene the instance holds no entry for is an answer, and reads as not added. No value where the
    /// answer establishes nothing about the scene.
    /// </remarks>
    public async Task<WhisparrAnswer<SceneOnInstance>> ReadSceneByRemoteIdAsync(
        string remoteId, CancellationToken ct)
    {
        var answered = await SceneRowsAsync(remoteId, ct).ConfigureAwait(false);

        // The route answers a held scene and an unheld one alike with a list, so a not-found is the
        // instance stating an absence too.
        return answered.StatusCode is (int)HttpStatusCode.NotFound
            ? new WhisparrAnswer<SceneOnInstance>(
                WhisparrOutcome.Accepted, answered.StatusCode, SceneOnInstance.NotAdded)
            : answered.Read(SceneRowProjector.SceneIn);
    }

    /// <summary>The scene <paramref name="remoteId"/> names, as an entity's catalogue lists it.</summary>
    public async Task<WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>>> ReadCatalogueSceneAsync(
        string remoteId, CancellationToken ct)
        => (await SceneRowsAsync(remoteId, ct).ConfigureAwait(false)).Read<IReadOnlyList<WhisparrCatalogueScene>>(
            body => WhisparrPayloadReader.ArrayIn(body) is { } rows
                ? [.. rows.Select(CatalogueSceneProjector.Scene).OfType<WhisparrCatalogueScene>()]
                : null);

    // Zero rows or exactly one. The instance matches the stash id query against each row's foreign id,
    // which is the identifier in whichever source it reads, so the query names a scene in either source.
    private Task<WhisparrAnswer<string>> SceneRowsAsync(string remoteId, CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.MovieApi api) => api.GetMovieAsync(
                stashId: Named(remoteId), cancellationToken: ct),
            ct);
}
