using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Cove.Core.Common;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Identity;

namespace WhisparrSync.Import;

// The scan and metadata services are optional: a container that cannot produce one must still load
// the extension rather than fail every request behind an unresolved dependency.
// It binds to the base DbContext, not the host's own context type, which this extension does not
// compile against. The host registers its context resolvable as the base type, so its overridden
// save still runs at runtime.
// One instance wraps one scope's context, and every read is a query rather than a walk of a
// navigation property, which would depend on what else the scope had loaded.
internal sealed class CoveLibraryPort(
    DbContext db,
    IScanService? scan,
    IMetadataServerService? metadata,
    CoveConfiguration? config,
    ILogger log) : ICoveLibraryPort
{
    public IReadOnlyList<string> ReadLibraryRoots() => ReadLibraryRoots(config);

    public IReadOnlyList<string> ReadConfiguredMetadataEndpoints()
        => config is null
            ? []
            : [.. config.Scraping.MetadataServers
                .Select(server => server.Endpoint)
                .Where(endpoint => !string.IsNullOrWhiteSpace(endpoint))];

    public async Task<LibraryImport> ImportVideoAsync(string path, int? videoId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (scan is null)
        {
            return new LibraryImport(LibraryImportOutcome.ServiceUnavailable, null);
        }

        IReadOnlyList<int> heldBefore = videoId is null
            ? []
            : await db.Set<VideoFile>()
                .AsNoTracking()
                .Where(file => file.VideoId == videoId)
                .Select(file => file.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

        // The host names an untitled item it is handed after the new file. The item is the one the
        // reader already has, so its title is read first and put back after the import.
        var earlierTitle = videoId is { } item
            ? await db.Set<Video>()
                .AsNoTracking()
                .Where(video => video.Id == item)
                .Select(video => video.Title)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false)
            : null;

        try
        {
            var imported = await scan.ImportDownloadedVideoAsync(path, videoId, ct).ConfigureAwait(false);
            if (videoId is not null && string.IsNullOrWhiteSpace(earlierTitle))
            {
                await RestoreTitleAsync(imported, earlierTitle, ct).ConfigureAwait(false);
            }

            return new LibraryImport(LibraryImportOutcome.Registered, imported)
            {
                FileId = await db.Set<VideoFile>()
                    .AsNoTracking()
                    .Where(file => file.VideoId == imported && !heldBefore.Contains(file.Id))
                    .OrderByDescending(file => file.Id)
                    .Select(file => (int?)file.Id)
                    .FirstOrDefaultAsync(ct)
                    .ConfigureAwait(false),
                HeldBefore = heldBefore,
            };
        }
        // The two the host's own import raises: the file is gone by the time it looks, and the row
        // it resolved is claimed by no item. Narrow on purpose, so a broader failure is not hidden.
        catch (Exception refused) when (refused is FileNotFoundException or InvalidOperationException)
        {
            WhisparrSyncLog.HostImportContained(log, WhisparrSyncLog.Classify(refused));
            return new LibraryImport(LibraryImportOutcome.HostRefused, null);
        }
    }

    // Marked modified whatever the tracked value is: the host wrote through its own context, so an
    // item this scope already tracks still holds the title from before the import.
    private async Task RestoreTitleAsync(int videoId, string? title, CancellationToken ct)
    {
        var video = await db.Set<Video>()
            .FirstAsync(item => item.Id == videoId, ct)
            .ConfigureAwait(false);
        video.Title = title;
        db.Entry(video).Property(item => item.Title).IsModified = true;
        await SaveAsync(ct).ConfigureAwait(false);
    }

    // One backstop pass runs every record over this context. Rows left on it make each later save
    // slower, and rows a save refused would be sent again, so every later record would fail on them.
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<int> DetachSupersededFilesAsync(
        int videoId, IReadOnlyList<int> superseded, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(superseded);

        // Tracked, because these rows are about to be written. The set is one item's files.
        var held = await db.Set<VideoFile>()
            .Where(file => file.VideoId == videoId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var detached = held.Where(file => superseded.Contains(file.Id)).ToList();
        if (detached.Count == 0 || held.Except(detached).MaxBy(file => file.Id) is not { } kept)
        {
            return 0;
        }

        foreach (var file in detached)
        {
            file.VideoId = null;
        }

        // The host plays and streams the item's primary file and never moves it off a detached one,
        // so a primary left on a superseded file leaves the item with nothing to play.
        var video = await db.Set<Video>()
            .FirstOrDefaultAsync(item => item.Id == videoId, ct)
            .ConfigureAwait(false);
        if (video is not null && detached.Any(file => file.Id == video.PrimaryFileId))
        {
            video.PrimaryFileId = kept.Id;
        }

        await SaveAsync(ct).ConfigureAwait(false);
        return detached.Count;
    }

    public async Task<bool> StartFollowUpScanAsync(IReadOnlyList<int> fileIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fileIds);

        if (scan is null)
        {
            return false;
        }

        var paths = await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => fileIds.Contains(file.Id))
            .Select(file => file.Path)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (paths.Count > 0)
        {
            scan.StartScan(new ScanOperationOptions
            {
                Paths = paths,
                IncludeUnchangedFilesInAssetGeneration = true,
            });
        }

        return true;
    }

    public async Task<HeldFile?> HeldFileAtAsync(string path, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(IsAt(path))
            .Select(file => new HeldFile(file.Id, file.VideoId))
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
    }

    // The instance can spell a folder in another case than the library does. Where the platform's file
    // names ignore case, both spellings are one file. The host indexes the upper-cased path.
    //
    // The database's upper() can leave letters outside ASCII as they are, where .NET changes them. So
    // the path is also folded by the database, which makes a stored path always match itself.
    // EF.Parameter keeps EF from folding it in .NET.
    [SuppressMessage("Globalization", "CA1304:Specify CultureInfo",
        Justification = "Translated to the provider's upper(), never run by the CLR.")]
    [SuppressMessage("Globalization", "CA1311:Specify a culture",
        Justification = "Translated to the provider's upper(), never run by the CLR.")]
    [SuppressMessage("Performance", "CA1862:Use the 'StringComparison' method overloads",
        Justification = "No provider translates the StringComparison overloads.")]
    private static Expression<Func<VideoFile, bool>> IsAt(string path)
    {
        if (FilesystemPaths.PathComparison == StringComparison.Ordinal)
        {
            return file => file.Path == path;
        }

        var folded = path.ToUpperInvariant();
        return file => file.Path.ToUpper() == folded
            || file.Path.ToUpper() == EF.Parameter(path).ToUpper();
    }

    // Cove stamps the instant in UTC, and a provider can read it back with no kind.
    public async Task<IReadOnlyList<HeldName>> HeldNamesOfAsync(int videoId, CancellationToken ct)
        => [.. (await db.Set<VideoFile>()
                .AsNoTracking()
                .Where(file => file.VideoId == videoId)
                .OrderBy(file => file.Path)
                .Select(file => new { file.Id, file.Path, file.CreatedAt, file.Size })
                .ToListAsync(ct)
                .ConfigureAwait(false))
            .Select(file => new HeldName(
                file.Id,
                file.Path,
                new DateTimeOffset(DateTime.SpecifyKind(file.CreatedAt, DateTimeKind.Utc)),
                file.Size))];

    public async Task<IdentityResolution> ResolveByRemoteIdAsync(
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
            0 => IdentityResolution.Unmatched,
            1 => IdentityResolution.At(videoIds[0]),
            _ => IdentityResolution.TooMany,
        };
    }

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
        await SaveAsync(ct).ConfigureAwait(false);
        return true;
    }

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

    public async Task<bool> EnrichAsync(
        int videoId, string endpoint, string remoteId, CancellationToken ct)
    {
        if (metadata is null)
        {
            return false;
        }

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
            await SaveAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Above the broad catch, so a shutdown classifies as cancelled rather than as a failure.
            throw;
        }
#pragma warning disable CA1031 // Raised on as its own kind, never handled here.
        catch (Exception failure)
        {
            // The source has already answered here, so a caller told only that the call failed
            // would report the source, which is not what failed.
            throw new EnrichmentNotCommittedException(failure);
        }
#pragma warning restore CA1031

        return true;
    }

    // The one reading of the host's configured library paths: blank entries dropped, absent
    // configuration an empty list. Static so callers outside the port share it rather than
    // projecting a second time and disagreeing about a blank entry.
    internal static IReadOnlyList<string> ReadLibraryRoots(CoveConfiguration? config)
        => config is null
            ? []
            : [.. config.CovePaths
                .Select(path => path.Path)
                .Where(path => !string.IsNullOrWhiteSpace(path))];
}
