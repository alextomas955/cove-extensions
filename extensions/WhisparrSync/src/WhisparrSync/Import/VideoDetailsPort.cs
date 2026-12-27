using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;

namespace WhisparrSync.Import;

/// <summary>The record a metadata source supplied could not be written to the library.</summary>
/// <remarks>
/// Raised apart from a source that applied nothing, because a caller that cannot tell the two apart
/// can only report the source, which in this case answered.
/// </remarks>
internal sealed class EnrichmentNotCommittedException(Exception inner)
    : Exception("The record the metadata source supplied could not be committed.", inner);

/// <summary>The scene a video of Cove's library is, and the details its source has for it.</summary>
/// <remarks>
/// Every read is taken live against the host and no match is cached, so no state of this
/// extension's can disagree with the library.
/// </remarks>
internal sealed class VideoDetailsPort(DbContext db, IMetadataServerService metadata, CoveConfiguration config)
{
    /// <summary>The endpoints of the metadata sources the host is configured with.</summary>
    /// <remarks>
    /// The host's own merge writes an identity row under the configured spelling and dedupes those
    /// rows by exact string, while resolving an endpoint to a source on the registrable domain. A
    /// stamp written under a different spelling of the same source acquires a second row on the
    /// next merge, with nothing at the database level to prevent it.
    /// </remarks>
    public IReadOnlyList<string> ReadConfiguredMetadataEndpoints()
        => [.. config.Scraping.MetadataServers
            .Select(server => server.Endpoint)
            .Where(endpoint => !string.IsNullOrWhiteSpace(endpoint))];

    /// <summary>Which video carries <paramref name="remoteId"/> for the source at <paramref name="endpoint"/>.</summary>
    /// <remarks>
    /// Endpoints are compared through <see cref="EndpointMatchGuard"/> rather than as strings, so a
    /// row stored under another spelling of the same source is found. Two videos carrying it is
    /// answered as such and never as the first of them.
    /// </remarks>
    public async Task<Resolved<int?>> ResolveByRemoteIdAsync(
        string endpoint, string remoteId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(remoteId);

        // Narrowed on the identifier in the query and on the endpoint in memory. The endpoint rule
        // is the host's and no provider can translate it; the identifier is what bounds the rows.
        var carriers = await db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => row.RemoteId == remoteId)
            .Select(row => new { row.VideoId, row.Endpoint })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var videoIds = carriers
            .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, endpoint))
            .Select(row => row.VideoId)
            .Distinct()
            .Take(2)
            .ToList();

        return videoIds.Count switch
        {
            0 => MonitorRefusalKind.NoIdentityInThisNamespace,
            1 => videoIds[0],
            _ => MonitorRefusalKind.SeveralIdentitiesInThisNamespace,
        };
    }

    /// <summary>Writes one identity row for <paramref name="videoId"/>, if it carries none yet.</summary>
    /// <remarks>
    /// There is no unique constraint on the video-and-endpoint pair, so the read this performs first
    /// is the only thing standing between one source and two rows.
    /// </remarks>
    /// <returns>Whether a row was written.</returns>
    public async Task<bool> StampIdentityAsync(
        int videoId, string endpoint, string remoteId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(remoteId);

        var stored = await db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => row.VideoId == videoId)
            .Select(row => row.Endpoint)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        if (stored.Exists(spelling => EndpointMatchGuard.SameSource(spelling, endpoint)))
        {
            return false;
        }

        db.Set<VideoRemoteId>().Add(new VideoRemoteId
        {
            VideoId = videoId,
            Endpoint = endpoint,
            RemoteId = remoteId,
        });
        await db.SaveAndForgetAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Whether every field <see cref="EnrichAsync"/> would overwrite on <paramref name="videoId"/> is
    /// blank.
    /// </summary>
    public Task<bool> HasNoDetailsAsync(int videoId, CancellationToken ct)
        => db.Set<Video>()
            .AsNoTracking()
            .AnyAsync(
                video => video.Id == videoId
                    && string.IsNullOrWhiteSpace(video.Title)
                    && string.IsNullOrWhiteSpace(video.Code)
                    && string.IsNullOrWhiteSpace(video.Details)
                    && string.IsNullOrWhiteSpace(video.Director)
                    && video.Date == null
                    && video.ProductionDate == null
                    && video.StudioId == null,
                ct);

    /// <summary>Applies the source's record for <paramref name="remoteId"/> to <paramref name="videoId"/>.</summary>
    /// <remarks>
    /// The host applies its record with the overwriting default when no import configuration is
    /// passed, and no configuration at that call would make a second application safe. A caller
    /// must never repeat this call for a scene that has details.
    /// </remarks>
    /// <returns>Whether the source applied a record.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="endpoint"/> matches no metadata source the host is configured with. A caller
    /// that cannot guarantee one must treat this as best-effort and catch it.
    /// </exception>
    /// <exception cref="EnrichmentNotCommittedException">
    /// The source applied its record and it could not be written.
    /// </exception>
    public async Task<bool> EnrichAsync(
        int videoId, string endpoint, string remoteId, CancellationToken ct)
    {
        // Tracked, with the identity rows loaded: the host's merge mutates the entity it is handed
        // and reads that collection before adding a row of its own. It saves nothing, so the save
        // below commits both.
        var video = await db.Set<Video>()
            .Include(item => item.RemoteIds)
            .FirstOrDefaultAsync(item => item.Id == videoId, ct)
            .ConfigureAwait(false);
        if (video is null)
        {
            return false;
        }

        try
        {
            if (!await metadata.MergeVideoAsync(video, endpoint, remoteId, null, ct).ConfigureAwait(false))
            {
                return false;
            }
        }
        catch
        {
            // The merge can raise after it has applied part of the record.
            db.ChangeTracker.Clear();
            throw;
        }

        try
        {
            await db.SaveAndForgetAsync(ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // The source has already answered here, so a caller told only that the call failed
            // would report the source, which is not what failed.
            throw new EnrichmentNotCommittedException(failure);
        }

        return true;
    }
}
