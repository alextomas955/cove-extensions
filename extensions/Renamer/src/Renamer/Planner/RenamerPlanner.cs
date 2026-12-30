using Renamer.Engine;
using Renamer.Options;

using static Renamer.Planner.PathOps;

namespace Renamer.Planner;

// Plans only: no file, folder or row changes here. The executor checks again before it acts.
public sealed class RenamerPlanner
{
    private readonly IRenamerDataPort _port;

    private const int MaxSuffixAttempts = 1000;

    public RenamerPlanner(IRenamerDataPort port) => _port = port;

    public async Task<RenamerPlan> PlanAsync(
        RenamerFileKind kind, int entityId, RenamerOptions options, RouteLookups lookups, CancellationToken ct)
    {
        var entity = await _port.LoadEntityAsync(kind, entityId, ct);
        return entity is null
            ? new RenamerPlan(entityId, kind, Array.Empty<RenamerPlanItem>())
            : await PlanLoadedEntity(entity, options, lookups, ct);
    }

    // A caller that executes several plans together passes one claimedTargets for all of them. Two entities that
    // render the same name would otherwise be planned at the same path. It maps each path to the file that gets it.
    public async Task<RenamerPlan> PlanLoadedEntity(
        RenamerEntity entity, RenamerOptions options, RouteLookups lookups, CancellationToken ct,
        Dictionary<string, string>? claimedTargets = null)
    {
        var gate = GateOf(entity, options);
        string? derivedTitle = MetadataProjector.DerivedTitle(entity, options);

        // The database knows nothing of a file planned a moment ago, so two files that render the same
        // name would be planned at one path without this.
        claimedTargets ??= new Dictionary<string, string>(PathComparer);

        var items = new List<RenamerPlanItem>(entity.Files.Count);
        foreach (var file in entity.Files)
        {
            ct.ThrowIfCancellationRequested();
            var route = DestinationResolver.Resolve(entity, file, options, lookups);
            var destination = route.Destination
                ?? options.KindDestination(entity.Kind)
                ?? new Destination { Root = options.FolderRoot, Template = options.FolderTemplate };

            // The route first, so that an excluded file is reported as excluded and not as gated.
            var skip = SkipByRoute(route) ?? gate ?? await SkipByRootAsync(destination.Root, route.MatchedRule, ct);
            if (skip is { } because)
            {
                items.Add(SkipItem(file, because.Status, because.Reason));
                continue;
            }

            var context = new EntityPlanContext(
                entity, options with { FolderTemplate = destination.Template }, destination, derivedTitle);
            var item = await PlanFileAsync(context, file, claimedTargets, ct);
            items.Add(item);

            // A file that stays where it is has a row there, so the database check already sees it.
            if (item.Status is RenamerStatus.Rename or RenamerStatus.Move)
            {
                claimedTargets[item.NewFullPath] = item.OldFullPath;
                foreach (var (from, to) in item.CaptionMoves ?? [])
                {
                    claimedTargets[to] = from;
                }
            }
        }

        return new RenamerPlan(entity.EntityId, entity.Kind, items);
    }

    // Null when the file may be planned, here and in the two methods below.
    private static (RenamerStatus Status, string Reason)? SkipByRoute(RouteResult route) => route.Category switch
    {
        RouteCategory.Excluded => (RenamerStatus.SkipExcluded, $"excluded: {route.MatchedRule}"),
        RouteCategory.RuleTimedOut => (RenamerStatus.SkipRuleTimedOut,
            $"skipped: the rule {route.MatchedRule} timed out matching this file's folder, so "
                + "whether it applies is unknown - simplify the pattern"),
        _ => null,
    };

    private async Task<(RenamerStatus Status, string Reason)?> SkipByRootAsync(
        string root, string rule, CancellationToken ct)
    {
        if (root.Length == 0)
        {
            return null;
        }

        // Checked on every plan, because the user may have removed the library path since choosing it.
        if (!IsLibraryPath(root))
        {
            return (RenamerStatus.SkipRootMissing,
                $"skipped: the destination root '{root}' chosen for rule '{rule}' is no longer one of Cove's "
                    + "library paths - re-pick it, or add that folder back to Cove's library paths");
        }

        // A move creates every missing folder above its target. For a drive that is not connected that
        // would make the library folder on the system disk and fill it, and the files would be hidden once
        // the drive is back. An empty mount-point folder still passes this check.
        return await _port.FolderExistsAsync(root, ct)
            ? null
            : (RenamerStatus.SkipRootMissing,
                $"skipped: the destination root '{root}' chosen for rule '{rule}' is not there now - its "
                    + "drive may not be connected");
    }

    // Equality in PathConfinement's terms, so that "G:/media/" matches a configured "G:\media".
    private bool IsLibraryPath(string root)
        => _port.LibraryRoots.Any(configured =>
            !string.IsNullOrWhiteSpace(configured)
            && PathConfinement.IsUnderRoot(root, configured)
            && PathConfinement.IsUnderRoot(configured, root));

    private static (RenamerStatus Status, string Reason)? GateOf(RenamerEntity entity, RenamerOptions options)
    {
        if (!options.IsKindEnabled(entity.Kind))
        {
            return (RenamerStatus.SkipKindOff,
                $"skipped: renaming is turned off for {entity.Kind.ToString().ToLowerInvariant()} items");
        }

        // An unorganized item with a destination of its own is routed there and not skipped.
        if (options.OnlyOrganized && !entity.Organized && options.UnorganizedDestination is null)
        {
            return (RenamerStatus.SkipNotOrganized, "skipped: item is not organized (only-organized gate)");
        }

        if (options.RequiredFields.Count > 0)
        {
            // Required fields belong to the item, so its first file answers for all of them.
            var sample = entity.Files.Count > 0 ? entity.Files[0] : null;
            if (sample is not null)
            {
                var (tokens, multi) = MetadataProjector.Project(entity, sample, options);
                foreach (var field in options.RequiredFields)
                {
                    if (TemplateEngine.ResolveField(tokens, multi, options, field, entity.Performers, entity.TagRefs).Length == 0)
                    {
                        return (RenamerStatus.SkipGated,
                            $"skipped: required field '{field}' is empty (require-fields gate)");
                    }
                }
            }
        }

        return null;
    }

    private async Task<RenamerPlanItem> PlanFileAsync(
        EntityPlanContext context, RenamerFile file, Dictionary<string, string> claimedTargets, CancellationToken ct)
    {
        var (entity, options, destination, derivedTitle) = context;
        string oldFullPath = JoinPath(file.ParentFolderPath, file.Basename);

        if (LeftAloneReason(file) is { } leftAlone)
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, oldFullPath, RenamerStatus.NoOp,
                file.Basename, file.ParentFolderPath, leftAlone);
        }

        var (tokens, multi) = MetadataProjector.Project(entity, file, options);
        var rendered = TemplateEngine.Render(tokens, multi, options, entity.Performers, entity.TagRefs);
        string newBasename = rendered.Filename + rendered.Ext;

        // A chosen root always moves the file there, even with no folder rendered under it. Without a
        // chosen root the file stays in its folder unless the template renders one.
        bool chosenRoot = destination.Root.Length > 0;
        bool isMove = chosenRoot || rendered.FolderPath.Length > 0;
        string? libraryRoot = LibraryRootFor(file, destination, isMove);

        // Under no library path there is nothing fixed to measure the destination from: the file's own
        // folder is where the last rename put it.
        if (isMove && libraryRoot is null)
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, oldFullPath, RenamerStatus.SkipUnanchored,
                file.Basename, file.ParentFolderPath,
                "skipped: this destination measures from the Cove library path holding the file, and "
                    + "this file is under none - add its folder to Cove's library paths, or pick a "
                    + "library path for the destination instead");
        }

        string anchor = isMove ? libraryRoot! : file.ParentFolderPath;
        var confined = PathConfinement.Resolve(
            anchor, rendered.FolderPath, newBasename, options);
        if (!confined.Accepted)
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, oldFullPath, RejectionStatus(confined.Rejection),
                file.Basename, file.ParentFolderPath, confined.Reason);
        }

        if (!await _port.SourceExistsAsync(oldFullPath, ct))
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, oldFullPath, RenamerStatus.SkipMissingSource,
                file.Basename, file.ParentFolderPath, "skipped: source file is missing on disk");
        }

        // Not taken from the confinement result, which for a relative library path resolves under a
        // placeholder folder. A folder that differs from the file's own only by case is that folder.
        string relTargetFolder = isMove ? JoinPath(libraryRoot!, rendered.FolderPath) : file.ParentFolderPath;
        if (PathsEqual(relTargetFolder, file.ParentFolderPath))
        {
            relTargetFolder = file.ParentFolderPath;
        }

        string computedFullPath = JoinPath(relTargetFolder, newBasename);
        if (string.Equals(computedFullPath, oldFullPath, StringComparison.Ordinal))
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, oldFullPath, RenamerStatus.NoOp,
                file.Basename, relTargetFolder, "no-op: file already at its computed destination");
        }

        // A null id means that Cove has no row with this path. The executor also finds a row in another case, and
        // looks for a free name again. A file planned before this one can be in the way, and FindFreeNameAsync
        // checks for that.
        int? targetFolderId = file.ParentFolderId;
        // Not for the file's own folder: finding the spelling on disk lists the parent folder, for each file.
        if (!string.Equals(relTargetFolder, file.ParentFolderPath, StringComparison.Ordinal))
        {
            (relTargetFolder, targetFolderId) = await FindFolderAsync(libraryRoot!, relTargetFolder, ct);
        }

        var settled = await FindFreeNameAsync(
            rendered, relTargetFolder, targetFolderId, file, options.DuplicateSuffixFormat,
            claimedTargets, ct);
        if (settled is not { } free)
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, JoinPath(relTargetFolder, newBasename),
                RenamerStatus.SkipCollision, newBasename, relTargetFolder,
                $"skipped: no free target name within {MaxSuffixAttempts} suffix attempts");
        }

        var (candidate, attempt) = free;

        // The number added to free a name makes the path longer, so it is measured again, from the same
        // folder as the first time.
        var recheck = PathConfinement.WithinBudget(confined.TargetFolderPath, candidate, options);
        if (!recheck.Accepted)
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, oldFullPath, RenamerStatus.SkipTooLong,
                file.Basename, file.ParentFolderPath, recheck.Reason);
        }

        string newFullPath = JoinPath(relTargetFolder, candidate);

        // The free name can be the one the file already has. Renaming it anyway would save it, and on an
        // automatic rename that save raises the update event again. The compare is exact, because a change
        // of case alone is a rename the user asked for.
        if (string.Equals(newFullPath, oldFullPath, StringComparison.Ordinal))
        {
            return new RenamerPlanItem(
                file.FileId, oldFullPath, oldFullPath, RenamerStatus.NoOp,
                file.Basename, relTargetFolder,
                "no-op: the name this file would take is in use by another file or subtitle in this folder, and "
                    + "the next free numbered name is the one this file already has");
        }

        bool suffixed = attempt > 0;
        bool sanitized = TemplateEngine.WouldSanitizeFilename(tokens, multi, options, entity.Performers, entity.TagRefs);

        return new RenamerPlanItem(
            file.FileId, oldFullPath, newFullPath,
            isMove ? RenamerStatus.Move : RenamerStatus.Rename,
            candidate, relTargetFolder, null, suffixed, sanitized, derivedTitle,
            rendered.Filename + rendered.Ext,
            CaptionMoves(file, ClearlyOwnCaptions(file), newFullPath).ToArray());
    }

    // Null when the file may be renamed.
    private static string? LeftAloneReason(RenamerFile file)
    {
        if (file.IsVideoSubtitle)
        {
            return "no-op: this file is a subtitle of a video and moves with it";
        }

        return file.IsInArchive ? "no-op: this image is inside an archive" : null;
    }

    // Cove finds a folder by its exact text, so a folder on disk with another spelling would get a second row.
    // Where Cove has a row for both spellings, its scan finds a file only under the spelling on disk.
    private async Task<(string Folder, int? Id)> FindFolderAsync(string root, string folder, CancellationToken ct)
    {
        string onDisk = PathsIgnoreCase ? await _port.SpellingOnDiskAsync(root, folder, ct) : folder;
        if (await _port.TryGetFolderIdAsync(onDisk, ct) is int id)
        {
            return (onDisk, id);
        }

        return !string.Equals(onDisk, folder, StringComparison.Ordinal)
            && await _port.TryGetFolderIdAsync(folder, ct) is int otherSpelling
                ? (folder, otherSpelling)
                : (onDisk, null);
    }

    // Null when the file does not move, or when no library path holds it.
    private string? LibraryRootFor(RenamerFile file, Destination destination, bool isMove)
    {
        if (destination.Root.Length > 0)
        {
            return destination.Root;
        }

        return isMove ? PathConfinement.ContainingRoot(file.ParentFolderPath, _port.LibraryRoots) : null;
    }

    private static RenamerStatus RejectionStatus(PathConfinement.ConfinementRejection rejection)
        => rejection == PathConfinement.ConfinementRejection.TooLong
            ? RenamerStatus.SkipTooLong
            : RenamerStatus.SkipNotAllowed;

    // Null when every attempt is taken. The claims are checked first, because that needs no query.
    private async Task<(string Candidate, int Attempt)?> FindFreeNameAsync(
        RenamerResult rendered, string relTargetFolder, int? targetFolderId, RenamerFile file,
        string suffixFormat, Dictionary<string, string> claimedTargets, CancellationToken ct)
    {
        string candidate = rendered.Filename + rendered.Ext;
        int attempt = 0;
        while (claimedTargets.ContainsKey(JoinPath(relTargetFolder, candidate))
            || (targetFolderId is int folderId
            && await _port.CollisionExistsAsync(folderId, candidate, file.FileId, ct))
            || await CaptionNameTakenAsync(file, JoinPath(relTargetFolder, candidate), claimedTargets, ct))
        {
            attempt++;
            if (attempt > MaxSuffixAttempts)
            {
                return null;
            }

            candidate = ApplySuffix(rendered.Filename, rendered.Ext, suffixFormat, attempt);
        }

        return (candidate, attempt);
    }

    // A caption that cannot get its new name stays behind, and Cove then looks for it in the wrong folder.
    private async Task<bool> CaptionNameTakenAsync(
        RenamerFile file, string newFullPath, Dictionary<string, string> claimedTargets, CancellationToken ct)
    {
        foreach (var (from, to) in CaptionMoves(file, ClearlyOwnCaptions(file), newFullPath))
        {
            // Two videos with one name share a subtitle, and it moves once.
            bool taken = claimedTargets.TryGetValue(to, out string? claimedBy)
                ? !PathsEqual(claimedBy, from)
                : await _port.SourceExistsAsync(to, ct);
            if (taken
                && !PathsEqual(from, to)
                && await _port.SourceExistsAsync(from, ct))
            {
                return true;
            }
        }

        return false;
    }

    // Cove lists "Beach 2.srt" under "Beach.mp4" too. The executor asks the database whose it is, and gives the
    // number then. That query for each file would make a dry run of a large library slow.
    private static IEnumerable<RenamerCaption> ClearlyOwnCaptions(RenamerFile file)
        => (file.Captions ?? []).Where(
            c => c.Filename.StartsWith(StemOf(file.Basename) + ".", StringComparison.OrdinalIgnoreCase));

    // Only the captions with the name of the file. Another one keeps its name, so a number would not help it.
    internal static IEnumerable<(string From, string To)> CaptionMoves(
        RenamerFile file, IEnumerable<RenamerCaption> captions, string newFullPath)
    {
        string stem = StemOf(file.Basename);
        string newStem = StemOf(BasenameOf(newFullPath));
        return captions
            .Where(c => c.Filename.StartsWith(stem, StringComparison.OrdinalIgnoreCase))
            .Select(c => (
                JoinPath(file.ParentFolderPath, c.Filename),
                JoinPath(DirOf(newFullPath), newStem + c.Filename[stem.Length..])));
    }

    // Options carries the resolved destination's folder template.
    private readonly record struct EntityPlanContext(
        RenamerEntity Entity, RenamerOptions Options, Destination Destination, string? DerivedTitle);

    private static RenamerPlanItem SkipItem(RenamerFile file, RenamerStatus status, string reason)
    {
        string oldFullPath = JoinPath(file.ParentFolderPath, file.Basename);
        return new RenamerPlanItem(file.FileId, oldFullPath, oldFullPath, status, file.Basename, file.ParentFolderPath, reason);
    }
}
