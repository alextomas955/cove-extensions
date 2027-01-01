using System.Diagnostics;
using Cove.Core.Events;
using Renamer.Options;
using Renamer.Planner;

using static Renamer.Execution.KindEvents;
using static Renamer.Planner.PathOps;

namespace Renamer.Execution;

// The order per file is fixed: check the target again, move on disk, save the row, check that Cove
// computed the same path, then journal and publish. A file whose save fails goes back on disk.
//
// Never set BaseFileEntity.Path: Cove computes it from Basename and ParentFolderId when the row is saved.
public sealed class RenamerExecutor
{
    private readonly IRenamerDataPort _port;
    private readonly IEventBus _eventBus;
    private readonly CoveRevertJournal _journal;
    private readonly string _runId;
    private readonly CrossVolumeMover _cross;
    private readonly MovedFileSaver _saver;

    private const int MaxSuffixAttempts = 1000;

    // One search sends every start of these names with every video extension.
    private const int CaptionsPerOwnerSearch = 20;

    // Goes with each update event, for the automatic rename. Null lets it act on the event.
    internal object? EventPayload { get; init; }

    // Names that another run still has to give. The plan left them free, and a new search for a name must too.
    internal IReadOnlyCollection<string> ReservedNames { get; init; } = [];

    // The free bytes of a volume. A test gives its own.
    internal Func<string, long> FreeSpaceProbe { get; init; } = FreeSpaceGuard.AvailableFreeSpace;

    // runId must be the id of a batch the caller opened. An undo cannot find a row of any other batch.
    public RenamerExecutor(IRenamerDataPort port, IEventBus eventBus, CoveRevertJournal journal, string runId,
        CrossVolumeMover? cross = null)
    {
        _port = port;
        _eventBus = eventBus;
        _journal = journal;
        _runId = runId;
        _cross = cross ?? new CrossVolumeMover();
        _saver = new MovedFileSaver(port, _cross);
    }

    // NewPath is the intended path on a skip or a failure. A renamed file can have a Reason too: it then says
    // what went wrong beside the rename, such as a sidecar that did not move.
    public sealed record ItemResult(int FileId, string OldPath, string NewPath, RenamerStatus Status, string? Reason);

    public sealed record RenamerRunResult(
        IReadOnlyList<ItemResult> Renamed,
        IReadOnlyList<ItemResult> Skipped,
        IReadOnlyList<ItemResult> Failed);

    // preResolvedFolderIds maps a target folder to its row id. A caller that runs this in parallel must pass
    // it: two workers that create the same folder row at once fail on Cove's unique index.
    public async Task<RenamerRunResult> ExecuteAsync(
        RenamerPlan plan, RenamerOptions options,
        IReadOnlyDictionary<string, int>? preResolvedFolderIds = null, CancellationToken ct = default)
    {
        var buckets = new ResultBuckets([], [], []);

        foreach (var item in plan.Items)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var claim = FileClaim.TryTake(item.OldFullPath);
                if (claim is null)
                {
                    buckets.Skipped.Add(new ItemResult(item.FileId, item.OldFullPath, item.NewFullPath,
                        MoveOutcomeClassifier.StatusFor(MoveOutcome.Locked), FileClaim.Refused));
                    continue;
                }

                // Read for each file, because copying the one before it can take minutes.
                var entity = await _port.LoadEntityAsync(plan.Kind, plan.EntityId, ct);
                var filesById = entity?.Files.ToDictionary(f => f.FileId) ?? [];
                await ExecuteItemAsync(plan, item, options, filesById, preResolvedFolderIds, buckets, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A failed save is handled inside the item. Anything else fails this one item.
                buckets.Failed.Add(new ItemResult(item.FileId, item.OldFullPath, item.NewFullPath, RenamerStatus.Failed,
                    $"unexpected error: {ex.Message}"));
            }
        }

        return new RenamerRunResult(buckets.Renamed, buckets.Skipped, buckets.Failed);
    }

    private sealed record ResultBuckets(List<ItemResult> Renamed, List<ItemResult> Skipped, List<ItemResult> Failed)
    {
        // Failed and not skipped, because the user has to do something first. A cancel is their own.
        public List<ItemResult> NotMoved(MoveOutcome outcome)
            => outcome is MoveOutcome.Cancelled ? Skipped : Failed;
    }

    private sealed record MovedItem(
        RenamerPlanItem Item,
        RenamerFile? SrcFile,
        bool IsMove,
        string NewFull,
        IReadOnlyList<SidecarMove> MovedSidecars,
        List<(int CaptionId, string NewFilename)> AppliedCaptionRenames);

    private async Task ExecuteItemAsync(
        RenamerPlan plan, RenamerPlanItem item, RenamerOptions options,
        IReadOnlyDictionary<int, RenamerFile> filesById,
        IReadOnlyDictionary<string, int>? preResolvedFolderIds,
        ResultBuckets buckets,
        CancellationToken ct)
    {
        var srcFile = filesById.GetValueOrDefault(item.FileId);
        if (await SkipBeforeMoveAsync(item, srcFile, ct) is { } skip)
        {
            buckets.Skipped.Add(skip);
            return;
        }

        bool isMove = item.Status == RenamerStatus.Move;

        int targetFolderId = await ResolveTargetFolderIdAsync(item, isMove, srcFile, preResolvedFolderIds, ct);

        // The library may have changed since the plan was made.
        string targetFolder = item.TargetFolderPath;
        var captions = await OwnCaptionsAsync(srcFile, ct);
        var (candidate, newFull, isFree) = await FindFreeTargetNameAsync(
            item, targetFolderId, newPath => RenamerPlanner.CaptionMoves(srcFile!, captions, newPath), options, ct);
        if (!isFree)
        {
            buckets.Skipped.Add(new ItemResult(item.FileId, item.OldFullPath, newFull, RenamerStatus.SkipCollision,
                $"skipped: no free target name within {MaxSuffixAttempts} suffix attempts"));
            return;
        }

        // The search can end at the name the file has already. A save would report a rename that did not happen,
        // and with auto-rename on it would do so after each edit.
        if (string.Equals(newFull, item.OldFullPath, StringComparison.Ordinal))
        {
            buckets.Skipped.Add(new ItemResult(item.FileId, item.OldFullPath, newFull, RenamerStatus.NoOp,
                "no-op: the next free name is the one this file already has"));
            return;
        }

        // The number added here can make the name longer than any the plan measured.
        var budget = PathConfinement.WithinBudget(targetFolder, candidate, options);
        if (!budget.Accepted)
        {
            buckets.Skipped.Add(new ItemResult(item.FileId, item.OldFullPath, newFull, RenamerStatus.SkipTooLong,
                budget.Reason));
            return;
        }

        // Checked just before the copy, because another program may have filled the drive since the plan was made.
        if (FreeSpaceGuard.Shortfall(
                [(item.OldFullPath, newFull, srcFile?.SizeBytes ?? 0)], options.FreeSpaceHeadroomBytes, FreeSpaceProbe)
            .Count > 0)
        {
            buckets.Failed.Add(new ItemResult(item.FileId, item.OldFullPath, newFull, RenamerStatus.SkipNoSpace,
                "the copy would leave too little free space on the other drive"));
            return;
        }

        var (plannedSidecars, captionRenames, sidecarWarnings) = PlanSidecarMoves(
            srcFile, captions, item.OldFullPath, targetFolder, candidate, options);

        // Disk before database, so that a failed move leaves no row naming a file that is not there.
        bool sameVolume = VolumeClassifier.SameVolume(item.OldFullPath, newFull);

        var move = await Movers.MoveAsync(
            sameVolume, _cross, ToNative(item.OldFullPath), ToNative(newFull),
            [.. plannedSidecars.Select(s => new SidecarMove(ToNative(s.From), ToNative(s.To)))], ct);
        var movedSidecars = move.MovedSidecars;
        var moverWarnings = move.Warnings;

        // Another file took the name after it was found free. The next search sees it on disk. A rename that
        // changes only case is its own target, and searching again would find the same name.
        if (move.Outcome == MoveOutcome.TargetExists && !IsSelfPath(newFull, item.OldFullPath))
        {
            await ExecuteItemAsync(plan, item, options, filesById, preResolvedFolderIds, buckets, ct);
            return;
        }

        if (!move.Moved)
        {
            buckets.NotMoved(move.Outcome).Add(new ItemResult(
                item.FileId, item.OldFullPath, newFull,
                MoveOutcomeClassifier.StatusFor(move.Outcome), move.Reason));
            return;
        }

        // A caption that stayed on disk keeps its stored name.
        var movedCaptionNames = movedSidecars
            .Select(s => BasenameOf(NormalizeSlash(s.To)))
            .ToHashSet(StringComparer.Ordinal);
        var appliedCaptionRenames = captionRenames
            .Where(cr => movedCaptionNames.Contains(cr.NewFilename))
            .ToList();

        var mutation = new RenamerFileMutation(
            item.FileId, candidate, isMove ? targetFolderId : null,
            appliedCaptionRenames.Count > 0 ? appliedCaptionRenames : null,
            item.DerivedTitle is { Length: > 0 } derived
                ? new RenamerEntityTitleWrite(plan.Kind, plan.EntityId, derived)
                : null);

        var failure = await _saver.SaveOrPutBackAsync(
            new CompletedMove(item.OldFullPath, newFull, sameVolume, movedSidecars, srcFile), mutation);
        if (failure is not null)
        {
            buckets.Failed.Add(new ItemResult(item.FileId, item.OldFullPath, newFull, RenamerStatus.Failed,
                DescribeFailure(item, newFull, failure)));
            return;
        }

        var moved = new MovedItem(item, srcFile, isMove, newFull, movedSidecars, appliedCaptionRenames);
        var postCommitWarnings = await RunPostCommitStepsAsync(plan, moved, options);

        var itemWarnings = sidecarWarnings.Concat(moverWarnings).Concat(postCommitWarnings).ToList();
        buckets.Renamed.Add(new ItemResult(item.FileId, item.OldFullPath, newFull, item.Status,
            itemWarnings.Count > 0 ? string.Join("; ", itemWarnings) : null));
    }

    // Null when the item can go on.
    private async Task<ItemResult?> SkipBeforeMoveAsync(
        RenamerPlanItem item, RenamerFile? srcFile, CancellationToken ct)
    {
        if (item.Status is not (RenamerStatus.Rename or RenamerStatus.Move))
        {
            return new ItemResult(item.FileId, item.OldFullPath, item.NewFullPath, item.Status, item.Reason);
        }

        // Cove gave the file to another item, or removed its record, since the plan was made. The planned name is
        // this item's, and the file's captions are no longer here to move with it.
        if (srcFile is null)
        {
            return new ItemResult(item.FileId, item.OldFullPath, item.NewFullPath, RenamerStatus.NoOp,
                "no-op: the file no longer belongs to this item");
        }

        // Another rename took the file since the plan was made. Its old copy can still be on disk, when a program
        // had it open, and moving that would leave the listed file without a row.
        if (!PathsEqual(JoinPath(srcFile.ParentFolderPath, srcFile.Basename), item.OldFullPath))
        {
            return new ItemResult(item.FileId, item.OldFullPath, item.NewFullPath, RenamerStatus.NoOp,
                "no-op: another rename has moved this file");
        }

        // Checked first, because the mover reports a missing file as an IOException, which would call a file
        // that is gone "in use".
        if (!File.Exists(ToNative(item.OldFullPath)))
        {
            return new ItemResult(item.FileId, item.OldFullPath, item.NewFullPath,
                RenamerStatus.SkipMissingSource, "skipped: source file is missing on disk");
        }

        // The plan checked this too, but a drive can go away during a long run. The move would then create
        // the library folder on another drive.
        if (item.Status == RenamerStatus.Move
            && PathConfinement.ContainingRoot(item.TargetFolderPath, _port.LibraryRoots) is { } root
            && !await _port.FolderExistsAsync(root, ct))
        {
            return new ItemResult(item.FileId, item.OldFullPath, item.NewFullPath, RenamerStatus.SkipRootMissing,
                $"skipped: the library folder '{root}' is not there now - its drive may not be connected");
        }

        return null;
    }

    private async Task<int> ResolveTargetFolderIdAsync(
        RenamerPlanItem item, bool isMove, RenamerFile? srcFile,
        IReadOnlyDictionary<string, int>? preResolvedFolderIds, CancellationToken ct)
    {
        if (!isMove)
        {
            return srcFile?.ParentFolderId ?? 0;
        }

        return preResolvedFolderIds is not null
            && preResolvedFolderIds.TryGetValue(item.TargetFolderPath, out var preId)
                ? preId
                : await _port.GetOrCreateFolderIdAsync(item.TargetFolderPath, ct);
    }

    // When IsFree is false, the name is the last one tried.
    private async Task<(string Candidate, string NewFull, bool IsFree)> FindFreeTargetNameAsync(
        RenamerPlanItem item, int targetFolderId, Func<string, IEnumerable<(string From, string To)>> captionMoves,
        RenamerOptions options, CancellationToken ct)
    {
        string targetFolder = item.TargetFolderPath;
        var (filename, ext) = SplitBasename(item.UnnumberedBasename ?? item.NewBasename);
        string candidate = item.NewBasename;
        string newFull = JoinPath(targetFolder, candidate);
        int attempt = 0;
        // Where the volume ignores case, a rename that changes only case finds the file itself at the target.
        while ((File.Exists(ToNative(newFull)) && !IsSelfPath(newFull, item.OldFullPath))
               || ReservedNames.Contains(newFull, PathComparer)
               || await _port.CollisionExistsAsync(targetFolderId, candidate, item.FileId, ct)
               || captionMoves(newFull).Any(caption =>
                   !PathsEqual(caption.From, caption.To)
                   && (ReservedNames.Contains(caption.To, PathComparer) || File.Exists(ToNative(caption.To)))
                   && File.Exists(ToNative(caption.From))))
        {
            attempt++;
            if (attempt > MaxSuffixAttempts)
            {
                return (candidate, newFull, false);
            }
            candidate = ApplySuffix(filename, ext, options.DuplicateSuffixFormat, attempt);
            newFull = JoinPath(targetFolder, candidate);
        }

        return (candidate, newFull, true);
    }

    private static string DescribeFailure(RenamerPlanItem item, string newFull, SaveFailure failure)
        => failure switch
        {
            SaveFailure.NotSaved notSaved => notSaved.Reason,
            SaveFailure.PathMismatch mismatch => DescribeMismatch(item, newFull, mismatch),
            _ => throw new UnreachableException(),
        };

    private static string DescribeMismatch(
        RenamerPlanItem item, string newFull, SaveFailure.PathMismatch mismatch)
    {
        string what = $"recomputed Path '{mismatch.Recomputed}' != on-disk '{NormalizeSlash(newFull)}'";
        if (!mismatch.FileReturned)
        {
            return $"{what}; the file did NOT return to its old path, so the committed row is "
                + $"left naming the new one{mismatch.RollbackNote}";
        }

        string titleKept = item.DerivedTitle is { Length: > 0 }
            ? "; the filename-derived title recorded in that save was not reverted"
            : "";

        return mismatch.RowError is null
            ? $"{what}; rolled back{titleKept}{mismatch.RollbackNote}"
            : $"{what}; file rolled back, database row NOT confirmed at the old path: "
              + $"{mismatch.RowError}{titleKept}{mismatch.RollbackNote}";
    }

    // The save is committed, so a failure here is a warning. Moving the file back would undo a rename the
    // database already holds.
    private async Task<List<string>> RunPostCommitStepsAsync(
        RenamerPlan plan, MovedItem moved, RenamerOptions options)
    {
        var item = moved.Item;
        var postCommitWarnings = new List<string>();

        // Not cancellable: without this row the file cannot be put back by an undo. Seq is assigned on append.
        try
        {
            var delta = BuildRevertDelta(moved.SrcFile, moved.MovedSidecars, moved.AppliedCaptionRenames);
            await _journal.AppendAsync(
                new RevertRow(_runId, Seq: 0, plan.EntityId, item.FileId, item.OldFullPath, delta.Serialize()),
                CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            postCommitWarnings.Add($"revert-log entry not written: {ex.Message}");
        }

        try
        {
            _eventBus.Publish(
                new EntityEvent(EventTypeFor(plan.Kind), EntityTypeName(plan.Kind), plan.EntityId, EventPayload));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            postCommitWarnings.Add($"rename event not published: {ex.Message}");
        }

        // Last, because a failed save moves the file back into this folder.
        if (moved.IsMove && options.RemoveEmptyFolder && !PathsEqual(DirOf(item.OldFullPath), DirOf(moved.NewFull)))
        {
            try
            {
                var (_, cleanupWarning) = EmptySourceFolderCleaner.TryRemoveIfEmpty(
                    DirOf(item.OldFullPath), _port.LibraryRoots);
                if (cleanupWarning is not null)
                {
                    postCommitWarnings.Add(cleanupWarning);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                postCommitWarnings.Add($"empty-folder cleanup skipped: {ex.Message}");
            }
        }

        return postCommitWarnings;
    }

    // Cove lists a caption under every video whose name it starts with, so "Beach" also lists "Beach 2.srt".
    // It belongs to the video with the longest such name. The rows are read and not the disk, because a video
    // that another worker renames keeps its old row until its captions have moved too.
    private async Task<IReadOnlyList<RenamerCaption>> OwnCaptionsAsync(RenamerFile? srcFile, CancellationToken ct)
    {
        if (srcFile?.Captions is not { Count: > 0 } captions)
        {
            return [];
        }

        string stem = StemOf(srcFile.Basename);
        var own = new List<RenamerCaption>(captions.Count);
        foreach (var some in captions.Chunk(CaptionsPerOwnerSearch))
        {
            var owners = await OwnersAsync(srcFile.ParentFolderPath, stem, some, ct);
            foreach (var caption in some)
            {
                bool startsWithStem = caption.Filename.StartsWith(stem, StringComparison.OrdinalIgnoreCase);
                bool hasOtherOwner = owners.Any(other =>
                    (!startsWithStem || other.Length > stem.Length)
                    && caption.Filename.StartsWith(other, StringComparison.OrdinalIgnoreCase));

                // Cove lists a caption that went with its owner until it reads this video again.
                if (!hasOtherOwner
                    && (startsWithStem
                        || await _port.SourceExistsAsync(JoinPath(srcFile.ParentFolderPath, caption.Filename), ct)))
                {
                    own.Add(caption);
                }
            }
        }

        return await WithoutLeftBehindAsync(srcFile, stem, own, ct);
    }

    // A caption that could not get its new name stayed when its video was renamed, and only its row still says
    // which video that was. So a caption stays while a video lists it whose name does not explain why. A name
    // that goes on with a dot, such as "Beach.en.srt", is clear enough to go with "Beach".
    private async Task<IReadOnlyList<RenamerCaption>> WithoutLeftBehindAsync(
        RenamerFile srcFile, string stem, List<RenamerCaption> own, CancellationToken ct)
    {
        string[] unclear = [.. own
            .Select(c => c.Filename)
            .Where(name => !name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase))];
        if (unclear.Length == 0)
        {
            return own;
        }

        var leftBehind = (await _port.OtherVideosListingAsync(srcFile.ParentFolderId, srcFile.FileId, unclear, ct))
            .Where(listed => !listed.Caption.StartsWith(stem, StringComparison.OrdinalIgnoreCase)
                || !listed.Caption.StartsWith(StemOf(listed.Video), StringComparison.OrdinalIgnoreCase))
            .Select(listed => listed.Caption)
            .ToHashSet();
        return [.. own.Where(c => !leftBehind.Contains(c.Filename))];
    }

    private async Task<HashSet<string>> OwnersAsync(
        string folderPath, string videoStem, RenamerCaption[] captions, CancellationToken ct)
    {
        var owners = captions.SelectMany(c => PossibleOwnerStems(StemOf(c.Filename), videoStem))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (owners.Count > 0)
        {
            owners.IntersectWith((await _port.VideoNamesWithStemsAsync(folderPath, owners, ct)).Select(StemOf));
        }

        return owners;
    }

    // Every start of the caption's name, except one that is no longer than the name of the video that lists it.
    private static IEnumerable<string> PossibleOwnerStems(string captionStem, string videoStem)
    {
        int shortest = captionStem.StartsWith(videoStem, StringComparison.OrdinalIgnoreCase) ? videoStem.Length + 1 : 1;
        for (int length = shortest; length <= captionStem.Length; length++)
        {
            // Postgres refuses text that ends in the middle of a character.
            if (!char.IsHighSurrogate(captionStem[length - 1]))
            {
                yield return captionStem[..length];
            }
        }
    }

    // A file taken by its extension has no database row, so it is only moved and never renamed as a caption.
    private static (List<SidecarMove> plannedSidecars,
        List<(int CaptionId, string NewFilename)> captionRenames,
        List<string> warnings)
        PlanSidecarMoves(
            RenamerFile? srcFile, IReadOnlyList<RenamerCaption> captions, string oldFullPath, string targetFolder,
            string candidate, RenamerOptions options)
    {
        string oldDir = DirOf(oldFullPath);
        string newStem = StemOf(candidate);
        var plannedSidecars = new List<SidecarMove>(captions.Count);
        var captionRenames = new List<(int CaptionId, string NewFilename)>(captions.Count);
        var warnings = new List<string>();
        string oldStem = StemOf(srcFile?.Basename ?? "");
        bool HasOwnStem(RenamerCaption cap) => cap.Filename.StartsWith(oldStem, StringComparison.OrdinalIgnoreCase);

        // First the ones with the name of the video, so that they get the new name.
        foreach (var cap in captions.OrderByDescending(HasOwnStem))
        {
            // A separator or ".." in a stored caption name would move a file outside the two folders, and
            // nothing after this checks it.
            if (!IsPlainBasename(cap.Filename))
            {
                warnings.Add($"sidecar skipped: caption filename '{cap.Filename}' is not a plain basename");
                continue;
            }

            // "video.en.vtt" beside "video.mkv" becomes "<newStem>.en.vtt". One with another stem keeps its name.
            string newCaptionName = HasOwnStem(cap) ? newStem + cap.Filename[oldStem.Length..] : cap.Filename;
            var move = new SidecarMove(JoinPath(oldDir, cap.Filename), JoinPath(targetFolder, newCaptionName));
            if (string.Equals(move.From, move.To, StringComparison.Ordinal))
            {
                continue;
            }

            if (plannedSidecars.Any(s => PathsEqual(s.To, move.To)))
            {
                warnings.Add($"sidecar skipped: another caption gets the name '{newCaptionName}'");
                continue;
            }

            plannedSidecars.Add(move);
            captionRenames.Add((cap.CaptionId, newCaptionName));
        }

        if (srcFile is not null && options.AssociatedExtensions.Count > 0)
        {
            PlanNeighborMoves(srcFile, oldDir, targetFolder, newStem, options.AssociatedExtensions, plannedSidecars);
        }

        return (plannedSidecars, captionRenames, warnings);
    }

    // Compared without case in code, because File.Exists does that only where the volume does.
    private static void PlanNeighborMoves(
        RenamerFile srcFile, string oldDir, string targetFolder, string newStem,
        IReadOnlyList<string> associatedExtensions, List<SidecarMove> plannedSidecars)
    {
        string srcStem = StemOf(srcFile.Basename);
        var neighborExtensions = SameStemExtensions(oldDir, srcStem);

        foreach (var raw in associatedExtensions)
        {
            if (LeafExtension(raw) is not { } normExt)
            {
                continue;
            }

            if (!neighborExtensions.TryGetValue(normExt, out string? diskExt))
            {
                continue;
            }

            // Both sides use the spelling on disk, so the file keeps the case its extension has.
            string source = JoinPath(oldDir, srcStem + "." + diskExt);
            string target = JoinPath(targetFolder, newStem + "." + diskExt);

            // An in-place rename would otherwise report its own target as taken.
            if (string.Equals(source, target, StringComparison.Ordinal))
            {
                continue;
            }

            // A tracked caption can also match a listed extension.
            if (plannedSidecars.Any(s => PathsEqual(s.From, source)))
            {
                continue;
            }

            plannedSidecars.Add(new SidecarMove(source, target));
        }
    }

    // Null when the entry is empty or is not just an extension.
    private static string? LeafExtension(string raw)
    {
        string normExt = raw.StartsWith('.') ? raw[1..] : raw;
        if (normExt.Length == 0)
        {
            return null;
        }

        // An entry such as "srt/../../elsewhere" would move a file outside the folder.
        if (normExt.IndexOfAny(['/', '\\']) >= 0 || normExt.Contains(".."))
        {
            return null;
        }

        return normExt;
    }

    // Tests both separators, because Path.GetFileName knows only the running platform's and the row may come
    // from another one.
    private static bool IsPlainBasename(string filename)
        => filename.Length > 0
            && filename.IndexOfAny(['/', '\\']) < 0
            && !filename.Contains("..", StringComparison.Ordinal)
            && string.Equals(Path.GetFileName(filename), filename, StringComparison.Ordinal);

    // A wildcard in the stem widens the search pattern, so the exact compare below decides. When a file exists
    // in two spellings the first in ordinal order wins, so the choice does not vary with the file system.
    private static Dictionary<string, string> SameStemExtensions(string dir, string stem)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string nativeDir = ToNative(dir);
        if (!Directory.Exists(nativeDir))
        {
            return found;
        }

        foreach (string path in Directory.EnumerateFiles(nativeDir, stem + ".*"))
        {
            string name = Path.GetFileName(path);
            if (name.Length <= stem.Length + 1
                || name[stem.Length] != '.'
                || !name.AsSpan(0, stem.Length).Equals(stem, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string ext = name[(stem.Length + 1)..];
            if (!found.TryGetValue(ext, out string? existing)
                || string.CompareOrdinal(ext, existing) < 0)
            {
                found[ext] = ext;
            }
        }

        return found;
    }

    // Records what really moved. A caption goes in under its old stored name, because the new name cannot be
    // turned back into it.
    private static RevertDelta BuildRevertDelta(
        RenamerFile? srcFile,
        IReadOnlyList<SidecarMove> movedSidecars,
        List<(int CaptionId, string NewFilename)> appliedCaptionRenames)
    {
        if (movedSidecars.Count == 0 && appliedCaptionRenames.Count == 0)
        {
            return RevertDelta.Empty;
        }

        // The save has overwritten these names, so the entity loaded before it is their only source.
        var originalCaptionNames = new Dictionary<int, string>();
        foreach (var cap in srcFile?.Captions ?? [])
        {
            originalCaptionNames[cap.CaptionId] = cap.Filename;
        }

        var captions = new List<RevertCaptionDelta>(appliedCaptionRenames.Count);
        foreach (var (captionId, _) in appliedCaptionRenames)
        {
            if (originalCaptionNames.TryGetValue(captionId, out var originalFilename))
            {
                captions.Add(new RevertCaptionDelta(captionId, originalFilename));
            }
        }

        return new RevertDelta(
            [.. movedSidecars.Select(s => new RevertSidecarDelta(NormalizeSlash(s.From), NormalizeSlash(s.To)))],
            captions);
    }

    private static bool IsSelfPath(string candidate, string sourceFullPath) => PathsEqual(candidate, sourceFullPath);
}
