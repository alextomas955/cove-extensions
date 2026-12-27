using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Refusals;

namespace WhisparrSync.Import;

/// <summary>The source and the identifier a delivery named, and the video that carries them.</summary>
internal sealed record DeliveredIdentity(
    string Endpoint, string RemoteId, Resolved<int?> Video)
{
    // The registrable domain, which is all a log line is given of the source.
    public string Source { get; } = EndpointMatchGuard.RegistrableDomain(Endpoint);
}

/// <summary>Finds the scene a delivery names, and gives an imported video that scene's details.</summary>
internal sealed class DeliveredIdentities(
    VideoDetailsPort videos, ProviderEndpointPort providers, ILogger<DeliveredIdentities> log)
{
    // A scene imported while this is so would get no details, and only the next delivery of its file
    // could add them. A delivery naming no source carries no identifier to stamp.
    public bool HasNoMetadataServer(MetadataSource? source)
        => source is { } named && providers.Resolve(named) is null;

    // Null when the delivery carried no identifier. Such a delivery stamps and enriches nothing,
    // and the item is still created.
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

    // The host's merge with no import configuration overwrites its scalar fields, and no
    // configuration at that call would make it safe over a reader's own values. So it runs where the
    // item carried no row for the source before this delivery, and again only where the item has no
    // details at all, which is what a source that did not answer leaves.
    //
    // Answers whether this call gave the item its details. A source whose record is empty leaves the
    // item without any, and the merge runs again at every later delivery.
    public async Task<bool> StampAndEnrichAsync(
        DeliveredIdentity identity, int videoId, CancellationToken ct)
    {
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
            // Best-effort by the host's own documented contract.
            // A local rather than an argument: CA1873 reads a call in the argument of a line whose
            // level may be disabled as work that should not be done.
            var classified = WhisparrSyncLog.Classify(failure);
            WhisparrSyncLog.EnrichmentContained(log, identity.Source, classified);
        }

        return false;
    }
}
