using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Enums;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

/// <summary>The source answered, and its record could not be written to the library.</summary>
internal sealed class EnrichmentNotCommittedException(Exception inner)
    : Exception("The record the metadata source supplied could not be committed.", inner);

internal sealed class VideoDetailsPort(
    DbContext db, IMetadataServerService metadata, CoveConfiguration config, DownloadedMoviePort movies)
{
    // Cove overwrites filled fields when the request is null. No strategies means fill blank fields only.
    private static readonly MetadataServerVideoImportRequestDto FillBlankFields = new() { FieldStrategies = [] };

    /// <summary>
    /// As configured in Cove. A stamp under another spelling of the same source gets a second row
    /// on Cove's next merge.
    /// </summary>
    public IReadOnlyList<string> ReadConfiguredMetadataEndpoints()
        => [.. config.Scraping.MetadataServers
            .Select(server => server.Endpoint)
            .Where(endpoint => !string.IsNullOrWhiteSpace(endpoint))];

    /// <summary>
    /// Endpoints are compared through <see cref="EndpointMatchGuard"/>, so a row stored under
    /// another spelling of the source is found. Two videos carrying the identifier are a refusal. A movie
    /// does not count, or the file of the scene could take the place of the movie's own.
    /// </summary>
    public async Task<Resolved<int?>> ResolveByRemoteIdAsync(
        string endpoint, string remoteId, CancellationToken ct)
    {
        // Cove's endpoint rule cannot be translated into a query, so it is applied in memory.
        var carriers = await movies.SceneIdentities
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
            0 => RefusalKind.NoIdentityInThisNamespace,
            1 => videoIds[0],
            _ => RefusalKind.SeveralIdentitiesInThisNamespace,
        };
    }

    /// <summary>
    /// Writes a row if <paramref name="videoId"/> carries none yet, and answers whether it did. No
    /// unique constraint covers the video and endpoint, so only the read before the write prevents
    /// a second row.
    /// </summary>
    public async Task<bool> StampIdentityAsync(
        int videoId, string endpoint, string remoteId, CancellationToken ct)
    {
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

    /// <summary>Whether the video has none of the details that a metadata source gives.</summary>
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

    /// <summary>
    /// Fills the blank fields of <paramref name="videoId"/> from the source's record and answers
    /// whether there was one.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="endpoint"/> matches no metadata source configured in Cove.
    /// </exception>
    /// <exception cref="EnrichmentNotCommittedException">
    /// The source applied its record and it could not be written.
    /// </exception>
    public async Task<bool> EnrichAsync(
        int videoId, string endpoint, string remoteId, CancellationToken ct)
    {
        // Tracked, because Cove's merge changes the entity it is given and saves nothing itself. It
        // reads these collections before it adds a row. A row that is not loaded is added a second
        // time, and the save fails.
        var video = await db.Set<Video>()
            .Include(item => item.RemoteIds)
            .Include(item => item.Urls)
            .Include(item => item.VideoTags)
            .Include(item => item.VideoPerformers)
            .AsSplitQuery()
            .FirstOrDefaultAsync(item => item.Id == videoId, ct)
            .ConfigureAwait(false);
        if (video is null)
        {
            return false;
        }

        try
        {
            if (!await metadata.MergeVideoAsync(video, endpoint, remoteId, FillBlankFields, ct).ConfigureAwait(false))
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
            throw new EnrichmentNotCommittedException(failure);
        }

        return true;
    }

    /// <summary>
    /// Fills the blank fields of <paramref name="videoId"/> with what Whisparr says of the movie. Adds the
    /// studio and the performers that Cove has under the same id, and creates none.
    /// </summary>
    /// <param name="videoId">The video of the movie.</param>
    /// <param name="movie">The movie.</param>
    /// <param name="source">Where the ids of the studio and the performers are from. Null links
    /// none.</param>
    /// <param name="ct">Cancels the reads and the save.</param>
    public async Task FillFromMovieAsync(
        int videoId, WhisparrMovie movie, MetadataSource? source, CancellationToken ct)
    {
        var (studio, performers) = source is { } named
            ? await CreditsAsync(movie, IdentityEndpoint.StandardFor(named), ct).ConfigureAwait(false)
            : (null, []);
        var video = await db.Set<Video>()
            .Include(item => item.Urls)
            .Include(item => item.VideoPerformers)
            .AsSplitQuery()
            .FirstOrDefaultAsync(item => item.Id == videoId, ct)
            .ConfigureAwait(false);
        if (video is null)
        {
            return;
        }

        video.Title = string.IsNullOrWhiteSpace(video.Title) ? movie.Title : video.Title;
        video.Details = string.IsNullOrWhiteSpace(video.Details) ? movie.Description : video.Details;
        if (video.Date is null && movie.Date is { } released)
        {
            (video.Date, video.DatePrecision) = (released, DatePrecision.Day);
        }

        if (movie.WebPage is { } page && video.Urls.All(url => url.Url != page))
        {
            video.Urls.Add(new VideoUrl { Url = page });
        }

        video.StudioId ??= studio;
        foreach (var performer in performers.Where(id => video.VideoPerformers.All(on => on.PerformerId != id)))
        {
            video.VideoPerformers.Add(new VideoPerformer { PerformerId = performer });
        }

        await db.SaveAndForgetAsync(ct).ConfigureAwait(false);
    }

    // By id alone. Two studios or performers in Cove with the same id leave open which one is meant.
    private async Task<(int? Studio, IReadOnlyList<int> Performers)> CreditsAsync(
        WhisparrMovie movie, string endpoint, CancellationToken ct)
    {
        var studios = await db.Set<StudioRemoteId>()
            .Where(row => row.RemoteId == movie.StudioId)
            .Select(row => new { row.RemoteId, row.Endpoint, Id = row.StudioId })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var performers = await db.Set<PerformerRemoteId>()
            .Where(row => movie.PerformerIds.Contains(row.RemoteId))
            .Select(row => new { row.RemoteId, row.Endpoint, Id = row.PerformerId })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return (
            OneEach(studios.Select(row => (row.RemoteId, row.Endpoint, row.Id))).Cast<int?>().SingleOrDefault(),
            [.. OneEach(performers.Select(row => (row.RemoteId, row.Endpoint, row.Id))).Distinct()]);

        IEnumerable<int> OneEach(IEnumerable<(string RemoteId, string Endpoint, int Id)> rows)
            => rows
                .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, endpoint))
                .GroupBy(row => row.RemoteId, row => row.Id, StringComparer.Ordinal)
                .Select(carriers => carriers.Distinct().ToList())
                .Where(carriers => carriers.Count == 1)
                .Select(carriers => carriers[0]);
    }
}
