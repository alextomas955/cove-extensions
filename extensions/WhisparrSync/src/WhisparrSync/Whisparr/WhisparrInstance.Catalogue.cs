using System.Net;
using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    // What the log says such a read is about.
    internal const string EntityScenes = "the scenes of a studio or performer";

    // How many scenes one works answer may list. A row can be a few bytes, so the byte bound alone
    // would still admit millions of scenes.
    internal const int MaxCatalogueScenes = 100_000;

    /// <summary>
    /// The scenes Whisparr lists under <paramref name="foreignId"/>, in one request.
    /// </summary>
    // The works route answers not-found for an entity Whisparr does not hold.
    //
    // Streamed, because the route takes no paging and a large studio's answer passes the bound of
    // the generated client. The bytes read and the scenes held each have their own bound, and an
    // answer past either is refused whole.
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
            // Whisparr holds no such entity, so nothing was lost.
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
                // Not a list of rows, which establishes nothing about the catalogue.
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

    /// <summary>Reads which of <paramref name="foreignIds"/> Whisparr holds, and how, in one
    /// request.</summary>
    /// <remarks>
    /// Keyed in the caller's own spelling. An identifier with no key is one Whisparr says it does
    /// not hold. There is no row cap, because one would report the rest as absent with no error.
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

    /// <summary>
    /// The scene half of <see cref="ReadHeldEntitiesAsync"/>. A caller counting its whole library
    /// asks one bounded batch at a time. An item of another type than <paramref name="itemType"/> reads as
    /// one that Whisparr does not hold.
    /// </summary>
    public async Task<WhisparrAnswer<IReadOnlyDictionary<string, WhisparrHeldCard>>> ReadHeldSceneCardsAsync(
        IReadOnlyList<string> foreignIds,
        CancellationToken ct,
        WhisparrItemType itemType = WhisparrItemType.Scene,
        TimeSpan? budget = null)
    {
        if (foreignIds.Count == 0)
        {
            return NoneAsked;
        }

        List<string> wanted = [.. foreignIds];
        var answered = await GeneratedReadAsync(
                (WhisparrApi.MovieApi api) => api.PostMovieListAsync(wanted, ct), ct, budget)
            .ConfigureAwait(false);

        return HeldIn(answered, foreignIds, itemType);
    }

    private static WhisparrAnswer<IReadOnlyDictionary<string, WhisparrHeldCard>> NoneAsked
        => new(
            WhisparrOutcome.Accepted, null, new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal));

    // No value where the answer names no entries. An empty set would report every scene asked about
    // as one Whisparr does not hold.
    private WhisparrAnswer<IReadOnlyDictionary<string, WhisparrHeldCard>> HeldIn(
        WhisparrAnswer<string> answered,
        IReadOnlyCollection<string> asked,
        WhisparrItemType itemType = WhisparrItemType.Scene)
    {
        var held = answered.Read(body => HeldCardProjector.ByForeignId(body, asked, itemType));
        if (held is { StatusCode: { } status, Value: null })
        {
            RequestLost(Entities)($"answered {status} with no list it could read");
        }

        return held;
    }

    /// <summary>
    /// A scene Whisparr holds no entry for is an answer, and reads as not added. No value where the
    /// answer establishes nothing about the scene.
    /// </summary>
    public async Task<WhisparrAnswer<SceneOnInstance>> ReadSceneByRemoteIdAsync(
        string remoteId, CancellationToken ct)
    {
        var answered = await SceneRowsAsync(remoteId, ct).ConfigureAwait(false);

        // A not-found is Whisparr stating an absence too, beside the empty list.
        return answered.StatusCode is (int)HttpStatusCode.NotFound
            ? new WhisparrAnswer<SceneOnInstance>(
                WhisparrOutcome.Accepted, answered.StatusCode, SceneOnInstance.NotAdded)
            : answered.Read(SceneRowProjector.SceneIn);
    }

    public async Task<WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>>> ReadCatalogueSceneAsync(
        string remoteId, CancellationToken ct)
        => (await SceneRowsAsync(remoteId, ct).ConfigureAwait(false)).Read<IReadOnlyList<WhisparrCatalogueScene>>(
            body => WhisparrPayloadReader.ArrayIn(body) is { } rows
                ? [.. rows.Select(CatalogueSceneProjector.Scene).OfType<WhisparrCatalogueScene>()]
                : null);

    // Zero rows or exactly one. foreignId names a scene in whichever source Whisparr reads. stashId is
    // compared with the StashDB id first, which another title can have too.
    private Task<WhisparrAnswer<string>> SceneRowsAsync(string remoteId, CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.MovieApi api) => api.GetMovieAsync(
                foreignId: Named(remoteId), cancellationToken: ct),
            ct);
}
