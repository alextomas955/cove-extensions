using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

/// <summary>What a delivery named, and the videos that are it. A scene can be in Cove more than once.</summary>
internal abstract record DeliveredIdentity(IReadOnlyList<int> Videos)
{
    // Null for a movie, whose id names no scene.
    public virtual string? SceneId => null;

    // The video that the file is for. Of several, it is the one that has the file already.
    public int? VideoFor(int? holder)
        => Videos switch
        {
            [var only] => only,
            _ when holder is { } video && Videos.Contains(video) => video,
            _ => null,
        };
}

internal sealed record DeliveredScene(string Endpoint, string RemoteId, IReadOnlyList<int> Videos)
    : DeliveredIdentity(Videos)
{
    public override string? SceneId => RemoteId;

    // All a log line is given of the source.
    public string Source { get; } = EndpointMatchGuard.RegistrableDomain(Endpoint);
}

/// <summary><c>Stored</c> is what this extension knows of the movie, brought up to date.</summary>
internal sealed record DeliveredMovie(
    WhisparrMovie Movie, DownloadedMovieEntity Stored, MetadataSource? Source, IReadOnlyList<int> Videos)
    : DeliveredIdentity(Videos);

internal sealed class DeliveredIdentities(
    VideoDetailsPort videos,
    CoveLibraryPort library,
    DownloadedScenePort downloads,
    DownloadedMoviePort movies,
    ProviderEndpointPort providers,
    ILogger<DeliveredIdentities> log)
{
    // A scene imported while this is so would get no details, and only the next delivery of its
    // file could add them. A movie gets its details from the delivery.
    public bool HasNoMetadataServer(ImportCandidate candidate)
        => candidate is { Movie: null, Source: { } named } && providers.Resolve(named) is null;

    /// <summary>Whether Whisparr only reports back a file of this video that it has for the scene already.</summary>
    // Cove's scan can also have found a file that the user imported in Whisparr, and that one is not noted yet.
    //
    // Two videos can be one scene. Whisparr then can have a file of each, and only one of the two is noted. A
    // download that an earlier pass took does not take the note back from the other one.
    public async Task<bool> IsGivenBackAsync(ImportCandidate candidate, int videoId, CancellationToken ct)
    {
        if (candidate is not { Source: { } source, RemoteId: { } remoteId }
            || !(candidate.IsInPlace || candidate.ReadByAnEarlierPass))
        {
            return false;
        }

        if (await downloads.IsNotedAsync(remoteId, [videoId], ct).ConfigureAwait(false))
        {
            return candidate.IsInPlace;
        }

        var ofTheScene = await videos.VideosOfAsync(EndpointOf(source), remoteId, ct).ConfigureAwait(false);
        return ofTheScene.Contains(videoId)
            && await downloads.IsNotedAsync(remoteId, ofTheScene, ct).ConfigureAwait(false);
    }

    // Whether Whisparr is noted to have a file of the video. A movie finds its video by that note alone.
    public async Task<bool> IsNotedAsync(DeliveredIdentity identity, int videoId, CancellationToken ct)
        => identity.SceneId is not { } sceneId
            || await downloads.IsNotedAsync(sceneId, [videoId], ct).ConfigureAwait(false);

    // Null when the delivery carried no identifier. The file is still imported, without details.
    public async Task<DeliveredIdentity?> ReadAsync(
        ImportCandidate candidate, CancellationToken ct)
    {
        if (candidate.Movie is { } movie)
        {
            var stored = await movies.FindAsync(movie, candidate.Instance, ct).ConfigureAwait(false);
            return new DeliveredMovie(
                movie,
                stored,
                candidate.Source,
                await movies.VideoOfAsync(stored.Key, ct).ConfigureAwait(false) is { } video ? [video] : []);
        }

        if (candidate.Source is not { } source || string.IsNullOrWhiteSpace(candidate.RemoteId))
        {
            return null;
        }

        var endpoint = EndpointOf(source);
        return new DeliveredScene(
            endpoint,
            candidate.RemoteId,
            await videos.VideosOfAsync(endpoint, candidate.RemoteId, ct).ConfigureAwait(false));
    }

    private string EndpointOf(MetadataSource source)
        => IdentityEndpoint.Resolve(source, videos.ReadConfiguredMetadataEndpoints());

    // Whether the video of the scene or movie was deleted after the file came. One that another video has,
    // for example after a merge, is not deleted.
    public async Task<bool> WasDeletedSinceAsync(
        ImportCandidate candidate, DateTimeOffset importedAt, CancellationToken ct)
        => NotedAs(candidate) is { Count: > 0 } noted
            && await downloads.WasDeletedSinceAsync(noted, importedAt, ct).ConfigureAwait(false)
            && await ReadAsync(candidate, ct).ConfigureAwait(false) is { Videos.Count: 0 };

    // Whisparr can have given a movie a ThePornDB id since its delete was noted under the TMDb number.
    private static IReadOnlyList<string> NotedAs(ImportCandidate candidate)
        => candidate switch
        {
            { Movie: { TmdbId: { } tmdbId } movie } =>
                [MovieKey.Of(movie.ForeignId), MovieKey.Of(tmdbId.ToString(CultureInfo.InvariantCulture))],
            { Movie: { } movie } => [MovieKey.Of(movie.ForeignId)],
            { RemoteId: { } remoteId } => [remoteId],
            _ => [],
        };

    // Answers whether this call gave a scene its details, which is when Renamer can name its file. A movie
    // never says so: Renamer can put it in a folder with other videos, where Whisparr cannot use it.
    //
    // arrivedAt is where Whisparr has the file. It is null for a file that was in the library before this
    // delivery, unless Whisparr is still to be told of its place.
    public async Task<bool> SettleAsync(
        DeliveredIdentity identity, int videoId, string? arrivedAt, CancellationToken ct)
    {
        switch (identity)
        {
            case DeliveredScene scene:
                return await StampAndEnrichAsync(scene, videoId, arrivedAt, ct).ConfigureAwait(false);
            case DeliveredMovie movie:
                await RecordAndFillAsync(movie, videoId, arrivedAt, ct).ConfigureAwait(false);
                return false;
            default:
                throw new UnreachableException();
        }
    }

    // The source is asked where the item had no row for it before this delivery, and where the item has
    // no details at all, which is what a source that did not answer leaves. Another delivery of the same
    // scene does not put back a tag that the user removed.
    //
    // Answers whether this call gave the item its details.
    private async Task<bool> StampAndEnrichAsync(
        DeliveredScene identity, int videoId, string? arrivedAt, CancellationToken ct)
    {
        await downloads.RecordAsync(identity.RemoteId, videoId, arrivedAt, ct).ConfigureAwait(false);
        if (!await videos.StampIdentityAsync(videoId, identity.Endpoint, identity.RemoteId, ct)
                .ConfigureAwait(false)
            && !await library.HasNoDetailsAsync(videoId, ct).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            return await videos.EnrichAsync(videoId, identity.Endpoint, identity.RemoteId, ct)
                    .ConfigureAwait(false)
                && !await library.HasNoDetailsAsync(videoId, ct).ConfigureAwait(false);
        }
        catch (EnrichmentNotCommittedException failure)
        {
            WhisparrSyncLog.EnrichmentNotCommitted(log, identity.Source, failure);
        }
        catch (Exception failure) when (Containment.IsNotShutdown(failure, ct))
        {
            // A local, because CA1873 refuses a call in the argument of a line whose level may be
            // disabled.
            var classified = WhisparrSyncLog.Classify(failure);
            WhisparrSyncLog.EnrichmentContained(log, identity.Source, classified);
        }

        return false;
    }

    // The webhook names the studio and the performers without an id, so the history check, which has the
    // ids, is the one that ends the wait. A movie whose earlier video is deleted is a new video.
    private async Task RecordAndFillAsync(
        DeliveredMovie delivered, int videoId, string? arrivedAt, CancellationToken ct)
    {
        var stored = delivered.Stored;
        stored.AwaitsDetails |= delivered.Videos.Count == 0;
        await downloads.RecordAsync(stored, videoId, arrivedAt, ct).ConfigureAwait(false);
        if (!stored.AwaitsDetails)
        {
            return;
        }

        try
        {
            await videos.FillFromMovieAsync(videoId, delivered.Movie, delivered.Source, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (Containment.IsNotShutdown(failure, ct))
        {
            var classified = WhisparrSyncLog.Classify(failure);
            WhisparrSyncLog.MovieDetailsContained(log, classified);
            return;
        }

        if (delivered.Movie.NamesCredits)
        {
            stored.AwaitsDetails = false;
            await downloads.RecordAsync(stored, videoId, given: null, ct).ConfigureAwait(false);
        }
    }
}
