using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Refusals;

namespace WhisparrSync.Import;

/// <summary>
/// The source and the identifier a delivery named, and the video that carries them.
/// </summary>
internal sealed record DeliveredIdentity(
    string Endpoint, string RemoteId, Resolved<int?> Video)
{
    // All a log line is given of the source.
    public string Source { get; } = EndpointMatchGuard.RegistrableDomain(Endpoint);
}

internal sealed class DeliveredIdentities(
    VideoDetailsPort videos,
    DownloadedScenePort downloads,
    ProviderEndpointPort providers,
    ILogger<DeliveredIdentities> log)
{
    // A scene imported while this is so would get no details, and only the next delivery of its
    // file could add them.
    public bool HasNoMetadataServer(MetadataSource? source)
        => source is { } named && providers.Resolve(named) is null;

    // Null when the delivery carried no identifier. The file is still imported, without details.
    public async Task<DeliveredIdentity?> ReadAsync(
        ImportCandidate candidate, CancellationToken ct)
    {
        if (candidate.Source is not { } source || string.IsNullOrWhiteSpace(candidate.RemoteId))
        {
            return null;
        }

        var endpoint = IdentityEndpoint.Resolve(source, videos.ReadConfiguredMetadataEndpoints());

        return new DeliveredIdentity(
            endpoint,
            candidate.RemoteId,
            await videos.ResolveByRemoteIdAsync(endpoint, candidate.RemoteId, ct).ConfigureAwait(false));
    }

    // Whether the video of the scene was deleted after the file came. A scene that another video has, for
    // example after a merge, is not deleted.
    public async Task<bool> WasDeletedSinceAsync(
        ImportCandidate candidate, DateTimeOffset importedAt, CancellationToken ct)
        => candidate.RemoteId is { } remoteId
            && await downloads.WasDeletedSinceAsync(remoteId, importedAt, ct).ConfigureAwait(false)
            && await ReadAsync(candidate, ct).ConfigureAwait(false)
                is { Video.Refusal.Kind: RefusalKind.NoIdentityInThisNamespace };

    // The source is asked where the item had no row for it before this delivery, and where the item has
    // no details at all, which is what a source that did not answer leaves. Another delivery of the same
    // scene does not put back a tag that the user removed.
    //
    // Answers whether this call gave the item its details.
    public async Task<bool> StampAndEnrichAsync(
        DeliveredIdentity identity, int videoId, CancellationToken ct)
    {
        await downloads.RecordAsync(identity.RemoteId, videoId, ct).ConfigureAwait(false);
        if (!await videos.StampIdentityAsync(videoId, identity.Endpoint, identity.RemoteId, ct)
                .ConfigureAwait(false)
            && !await videos.HasNoDetailsAsync(videoId, ct).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            return await videos.EnrichAsync(videoId, identity.Endpoint, identity.RemoteId, ct)
                    .ConfigureAwait(false)
                && !await videos.HasNoDetailsAsync(videoId, ct).ConfigureAwait(false);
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
}
