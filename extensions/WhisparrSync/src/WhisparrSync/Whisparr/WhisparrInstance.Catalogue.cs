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
    // Adds the entity so the instance tracks its catalogue and wants none of it: the add carries the
    // flag governing whether an arrival is wanted, set so that nothing is.
    public Task<WhisparrResponse> TrackStudioCatalogueAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IStudioApi>().PostStudioAsync(
                WhisparrBodyProjector.TrackStudio(foreignId, defaults), ct));

    public Task<WhisparrResponse> TrackPerformerCatalogueAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IPerformerApi>().PostPerformerAsync(
                WhisparrBodyProjector.TrackPerformer(foreignId, defaults), ct));

    public Task<WhisparrResponse> TrackHeldStudioAsync(int entityId, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                WhisparrBodyProjector.TrackHeldStudio(entityId), ct));

    public Task<WhisparrResponse> TrackHeldPerformerAsync(int entityId, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IPerformerEditorApi>().PutPerformerEditorAsync(
                WhisparrBodyProjector.TrackHeldPerformer(entityId), ct));

    public Task<WhisparrResponse> AddSceneAsync(
        string foreignId, bool monitored, AddDefaults defaults, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IMovieApi>().PostMovieAsync(
                WhisparrBodyProjector.AddScene(foreignId, monitored, defaults), ct));

    public Task<WhisparrResponse> RefreshCatalogueAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => GeneratedCommandAsync(WhisparrBodyProjector.RefreshCatalogue(kind, entityId), ct);

    // The catalogue an entity's own scenes are read from, so the missing surface asks the metadata
    // source for no scene list. One request per entity. A works route answers only for an entity
    // the instance holds, so a not-found there is absence, not an empty catalogue.
    //
    // Streamed through the transport rather than read through the generated client, which buffers a
    // whole answer within the read bound: the route takes no paging, and a large studio's answer
    // passes that bound. Each row is projected and dropped before the next, so what is held is the
    // projected scenes alone. Re-issued once, as every read is, when no whole answer arrived.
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
                    .StreamAsync(binding.BaseAddress, binding.ApiKey, path, ReadWorksAsync, ct)
                    .ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is HttpRequestException or IOException)
            {
                // No whole answer arrived, which is the one failure a read may be re-issued after.
            }
        }

        return await transport
            .StreamAsync(binding.BaseAddress, binding.ApiKey, path, ReadWorksAsync, ct)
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
        var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                await foreach (var row in JsonSerializer
                    .DeserializeAsyncEnumerable<JsonNode>(stream, cancellationToken: ct)
                    .ConfigureAwait(false))
                {
                    if (CatalogueSceneProjector.Scene(row) is { } scene)
                    {
                        scenes.Add(scene);
                    }
                }
            }
            catch (JsonException failure)
            {
                // Not a list of rows at all, which establishes nothing about the catalogue.
                WhisparrSyncLog.SceneStatusReadContained(log, WhisparrSyncLog.Classify(failure));
                return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.NotReached);
            }
        }

        return WhisparrEntityCatalogue.Listing(scenes);
    }

    // One request for a page of entity cards, whatever the page holds. One list route per kind, and
    // neither answers for the other, so the two reads are issued apart.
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

    // One request for a batch of scenes. A page of cards asks it, and so does a count over the
    // whole library, one bounded batch at a time.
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
    // set would report every scene it asked about as one the instance does not hold.
    private static IReadOnlyDictionary<string, WhisparrHeldCard> HeldIn(
        WhisparrResponse answered, IReadOnlyCollection<string> asked)
    {
        if (answered.Outcome() is not MonitorRefusalKind.None)
        {
            throw new HttpRequestException(
                "The instance did not answer what it holds for the cards asked about.");
        }

        return HeldCardProjector.ByForeignId(answered.Body, asked)
            ?? throw new HttpRequestException(
                "The instance's answer could not be read as the entries it holds.");
    }

    // One key, single-valued: the route answers a one-row array, or an empty one for an id it
    // does not hold. The instance matches the stash id query against each row's foreign id, which
    // is the identifier in whichever source it reads, so the query names a scene in either source.
    public Task<WhisparrResponse> ReadSceneByRemoteIdAsync(string remoteId, CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMovieApi>().GetMovieAsync(
                stashId: Named(remoteId), cancellationToken: ct));
}
