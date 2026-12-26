using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Cove.Core.Common;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Identity;

namespace WhisparrSync.Import;

/// <summary>
/// The one class through which this extension reaches Cove's own library.
/// </summary>
/// <remarks>
/// Registering a file is the host's own operation, never rows written here: it also probes the
/// media, computes a hash, discovers caption sidecars, creates the folder row under a striped lock,
/// recomputes the item's aggregates and publishes the event a client listens for.
/// <para>
/// Every read is taken live against the host and no match is cached, so no state of this
/// extension's can disagree with the library.
/// </para>
/// </remarks>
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
    ILogger log)
{
    /// <summary>The host's configured library paths, blank entries dropped.</summary>
    public IReadOnlyList<string> ReadLibraryRoots() => ReadLibraryRoots(config);

    /// <summary>The endpoints of the metadata sources the host is configured with.</summary>
    /// <remarks>
    /// The host's own merge writes an identity row under the configured spelling and dedupes those
    /// rows by exact string, while resolving an endpoint to a source on the registrable domain. A
    /// stamp written under a different spelling of the same source acquires a second row on the
    /// next merge, with nothing at the database level to prevent it.
    /// </remarks>
    public IReadOnlyList<string> ReadConfiguredMetadataEndpoints()
        => config is null
            ? []
            : [.. config.Scraping.MetadataServers
                .Select(server => server.Endpoint)
                .Where(endpoint => !string.IsNullOrWhiteSpace(endpoint))];

    /// <summary>Registers the file at <paramref name="path"/> as a video.</summary>
    /// <remarks>
    /// <paramref name="path"/> must be one <see cref="PathCandidateGuard"/> constructed and a probe
    /// verified. The host's own import resolves a folder row from whatever directory it is handed
    /// and consults no library root, so passing a reported string here would register a file from
    /// outside the library and create an orphan folder tree for it.
    /// <para>
    /// A null <paramref name="videoId"/> lets the host decide. Supplying one leaves the item's title
    /// as it was, blank included: the host fills a blank title from the file name, and the port
    /// puts the blank back.
    /// </para>
    /// </remarks>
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

    /// <summary>
    /// Clears the video key on the file rows of <paramref name="videoId"/> that
    /// <paramref name="superseded"/> names.
    /// </summary>
    /// <remarks>
    /// The row's video key and nothing else. No file is moved, renamed or deleted in either
    /// system's storage, and this port declares no member that could.
    /// <para>
    /// The rows are one item's, so this is bounded by that item's file count, never by the library.
    /// Where no other row would be left on the item, nothing is detached.
    /// </para>
    /// <para>
    /// The item's file count, duration, resolution and path figures are recomputed by the host's
    /// save, which gathers both the current and the original value of a changed video key.
    /// </para>
    /// </remarks>
    /// <returns>How many rows were detached.</returns>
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

    /// <summary>Starts one host scan over the files at the rows in <paramref name="fileIds"/>.</summary>
    /// <remarks>
    /// Returns without waiting for the scan. Each path is read here, because the host skips a path
    /// with no file at it and a file can be renamed after its import.
    /// <para>
    /// The host's enqueue deduplicates nothing and defaults to exclusive, so one call per imported
    /// file would serialise a burst of grabs into a burst of library scans. A caller passes a batch.
    /// </para>
    /// <para>
    /// Otherwise-unchanged discovered files are included in the asset-generation pass: the files
    /// were registered before the scan job starts, so a pass that skipped them would find nothing
    /// to do.
    /// </para>
    /// </remarks>
    /// <returns>Whether the host's scan service could be reached at all.</returns>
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

    /// <summary>The file row the library holds at <paramref name="path"/>.</summary>
    /// <returns>
    /// Null when the library holds no row there. A row is answered as itself whether or not an item
    /// claims it, because those are different states and the caller has to act differently on each.
    /// </returns>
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

    /// <summary>The files <paramref name="videoId"/> holds.</summary>
    /// <returns>
    /// Empty where the item holds no file. Ordered by path, so two readings of one item name the same
    /// file first. Bounded by one item's file count, never by the library.
    /// </returns>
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

    /// <summary>Which video carries <paramref name="remoteId"/> for the source at <paramref name="endpoint"/>.</summary>
    /// <remarks>
    /// Endpoints are compared through <see cref="EndpointMatchGuard"/> rather than as strings, so a
    /// row stored under another spelling of the same source is found. Two videos carrying it is
    /// answered as such and never as the first of them.
    /// </remarks>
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
        await SaveAsync(ct).ConfigureAwait(false);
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
    /// <returns>Whether the host could be reached and applied a record.</returns>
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
