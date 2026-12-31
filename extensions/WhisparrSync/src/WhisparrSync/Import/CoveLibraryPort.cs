using System.Linq.Expressions;
using Cove.Core.Common;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;
using WhisparrSync.Paths;
using WhisparrSync.Research;

namespace WhisparrSync.Import;

/// <summary>
/// A null <c>VideoId</c> is a row that no item claims, which <see
/// cref="CoveLibraryPort.DetachSupersededFilesAsync"/> leaves. Cove's import throws for that path
/// when it is given no item.
/// </summary>
internal sealed record HeldFile(int FileId, int? VideoId);

/// <summary>
/// A rename or a move inside Cove keeps the row, so it keeps the size. While a move runs, the file can be at
/// neither path.
/// </summary>
internal sealed record HeldName(int FileId, string Path, long Size);

/// <summary>
/// <c>FileId</c> is the row the call attached to the item, and <c>HeldBefore</c> is the rows the
/// item held before it. Cove announces the import before the call returns, so another extension can
/// have renamed the new file already. A row's key does not change then.
/// </summary>
internal sealed record LibraryImport(int VideoId)
{
    public int? FileId { get; init; }

    public IReadOnlyList<int> HeldBefore { get; init; } = [];
}

/// <summary>
/// What Cove's library holds, and what a delivery adds to it or takes off a video. A file is
/// registered only by Cove's own import, which also probes the media, computes a hash, creates the
/// folder row and publishes the event.
/// </summary>
internal sealed class CoveLibraryPort(
    DbContext db,
    IScanService scan,
    DownloadResearch research,
    ILogger<CoveLibraryPort> log)
{
    /// <summary>
    /// Registers the file at <paramref name="path"/> as a video. The path must be one <see
    /// cref="PathCandidateGuard"/> built and a probe verified: Cove's import checks no library root
    /// and would create folder rows for a file outside the library.
    /// </summary>
    /// <remarks>
    /// A null <paramref name="videoId"/> lets Cove decide which item it is. A given item keeps its
    /// title, blank included.
    /// </remarks>
    /// <returns>Null where Cove would not take the file.</returns>
    public async Task<LibraryImport?> ImportVideoAsync(string path, int? videoId, CancellationToken ct)
    {
        IReadOnlyList<int> heldBefore = videoId is null
            ? []
            : await db.Set<VideoFile>()
                .AsNoTracking()
                .Where(file => file.VideoId == videoId)
                .Select(file => file.Id)
                .ToListAsync(ct)
                .ConfigureAwait(false);

        // Cove names an untitled item after the new file, so the title is read first and put back.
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
        // The two that Cove's import raises: the file is gone, and the row it found is claimed by
        // no item. A broader failure is not hidden.
        catch (Exception refused) when (refused is FileNotFoundException or InvalidOperationException)
        {
            WhisparrSyncLog.HostImportContained(log, WhisparrSyncLog.Classify(refused));
            return null;
        }
    }

    // Marked modified always, because Cove wrote through its own context and a tracked item still
    // holds the earlier title.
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
    /// Takes the file rows <paramref name="superseded"/> names off <paramref name="videoId"/>. No
    /// file on disk is moved, renamed or deleted. Where no other row would be left on the item,
    /// nothing is detached.
    /// </summary>
    /// <remarks>Cove's save recomputes the item's file count, duration, resolution and
    /// paths.</remarks>
    public async Task DetachSupersededFilesAsync(
        int videoId, IReadOnlyList<int> superseded, CancellationToken ct)
    {
        try
        {
            await DetachAsync(videoId, superseded, ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Renamer can rename the new file at the same time, which saves the video too.
            await DetachAsync(videoId, superseded, ct).ConfigureAwait(false);
        }
    }

    private async Task DetachAsync(int videoId, IReadOnlyList<int> superseded, CancellationToken ct)
    {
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

        // Cove plays the primary file and never moves it off a detached one, which would leave the
        // item with nothing to play.
        var video = await db.Set<Video>()
            .FirstOrDefaultAsync(item => item.Id == videoId, ct)
            .ConfigureAwait(false);
        if (video is not null && detached.Any(file => file.Id == video.PrimaryFileId))
        {
            video.PrimaryFileId = kept.Id;
        }

        await db.SaveAndForgetAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts one Cove scan over these files, and does not wait for it. Research looks at their videos
    /// once it is over.
    /// </summary>
    /// <remarks>
    /// Pass a batch. Cove's enqueue deduplicates nothing and defaults to exclusive, so one call per
    /// file would turn a burst of imports into as many scans. The paths are read here, because a
    /// file can be renamed after its import and Cove skips a path with no file.
    /// <para>
    /// Unchanged files are included, because these were registered before the scan and would
    /// otherwise get no perceptual hash. Research compares it.
    /// </para>
    /// </remarks>
    public async Task StartFollowUpScanAsync(IReadOnlyList<int> fileIds, CancellationToken ct)
    {
        var files = await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => fileIds.Contains(file.Id))
            .Select(file => new { file.Id, file.Path })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        if (files.Count > 0)
        {
            var scanJobId = scan.StartScan(new ScanOperationOptions
            {
                Paths = [.. files.Select(file => file.Path)],
                IncludeUnchangedFilesInAssetGeneration = true,
                GeneratePhashes = true,
            });
            research.NoteScan(scanJobId, [.. files.Select(file => file.Id)]);
        }
    }

    /// <summary>
    /// Null when the library holds no row at <paramref name="path"/>. A row is answered whether or
    /// not an item claims it.
    /// </summary>
    public async Task<HeldFile?> HeldFileAtAsync(string path, CancellationToken ct)
        => await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(IsAt(path))
            .Select(file => new HeldFile(file.Id, file.VideoId))
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

    // Whisparr can spell a folder in another case than the library does. Where file names ignore
    // case, both are one file. Cove indexes the upper-cased path.
    //
    // The database folds the parameter too, because its upper() can leave letters outside ASCII as
    // they are, where .NET changes them.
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

    /// <summary>Ordered by path, so two readings of one item name the same file first.</summary>
    public async Task<IReadOnlyList<HeldName>> HeldNamesOfAsync(int videoId, CancellationToken ct)
        => await db.Set<VideoFile>()
            .AsNoTracking()
            .Where(file => file.VideoId == videoId)
            .OrderBy(file => file.Path)
            .Select(file => new HeldName(file.Id, file.Path, file.Size))
            .ToListAsync(ct)
            .ConfigureAwait(false);
}
