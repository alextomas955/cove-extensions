using System.Linq.Expressions;
using Cove.Core.Common;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;
using WhisparrSync.Paths;

namespace WhisparrSync.Import;

/// <summary>A file row the library holds at one path.</summary>
/// <remarks>
/// A null video key is a row no item claims, the state
/// <see cref="CoveLibraryPort.DetachSupersededFilesAsync"/> leaves behind. Reading it as "the
/// library holds nothing here" would hand the host's own import a path it already has a row for and
/// no item to attach it to, which is the one input that import answers by throwing.
/// </remarks>
internal sealed record HeldFile(int FileId, int? VideoId);

/// <summary>One file row, where the library keeps its file, and when Cove first added it.</summary>
/// <remarks>
/// A rename or a move inside Cove keeps the row, so it keeps the instant and the size too. While a
/// move runs, the file can be at neither the old path nor the new one.
/// </remarks>
internal sealed record HeldName(int FileId, string Path, DateTimeOffset AddedAtUtc, long Size);

/// <summary>What one call to the host's own import produced.</summary>
/// <remarks>
/// <c>FileId</c> is the row the call attached to the item, and <c>HeldBefore</c> is the rows the item
/// held before the call. The host announces the import before the call returns, so another extension
/// can have renamed the new file already. A row's key does not change then, and its path does.
/// </remarks>
internal sealed record LibraryImport(int VideoId)
{
    public int? FileId { get; init; }

    public IReadOnlyList<int> HeldBefore { get; init; } = [];
}

/// <summary>
/// The files of Cove's own library: what it holds, and what a delivery adds to it or takes off a video.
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
// It binds to the base DbContext, not the host's own context type, which this extension does not
// compile against. The host registers its context resolvable as the base type, so its overridden
// save still runs at runtime.
// One instance wraps one scope's context, and every read is a query rather than a walk of a
// navigation property, which would depend on what else the scope had loaded.
internal sealed class CoveLibraryPort(
    DbContext db,
    IScanService scan,
    ILogger<CoveLibraryPort> log)
{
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
    /// <returns>Null where the host would not take the file.</returns>
    public async Task<LibraryImport?> ImportVideoAsync(string path, int? videoId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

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

            return new LibraryImport(imported)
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
            return null;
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
        await db.SaveAndForgetAsync(ct).ConfigureAwait(false);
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
    public async Task DetachSupersededFilesAsync(
        int videoId, IReadOnlyList<int> superseded, CancellationToken ct)
    {
        // Tracked, because these rows are about to be written. The set is one item's files.
        var held = await db.Set<VideoFile>()
            .Where(file => file.VideoId == videoId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var detached = held.Where(file => superseded.Contains(file.Id)).ToList();
        if (detached.Count == 0 || held.Except(detached).MaxBy(file => file.Id) is not { } kept)
        {
            return;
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

        await db.SaveAndForgetAsync(ct).ConfigureAwait(false);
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
    public async Task StartFollowUpScanAsync(IReadOnlyList<int> fileIds, CancellationToken ct)
    {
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
    private static Expression<Func<VideoFile, bool>> IsAt(string path)
    {
        if (FilesystemPaths.PathComparison == StringComparison.Ordinal)
        {
            return file => file.Path == path;
        }

        var folded = path.ToUpperInvariant();
        return file => StoredPath.Upper(file.Path) == folded
            || StoredPath.Upper(file.Path) == StoredPath.Upper(path);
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
}
