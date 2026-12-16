using System.Globalization;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// Resolved when the run starts, not when it was enqueued.
internal sealed record ReflectOwnedAiming(
    Func<string, CancellationToken, Task<AddressedFolder>> Address,
    Func<JsonArray, CancellationToken, Task<bool>> Attach);

// One entity's run, aimed once per run or once per selection. Source is the metadata source the
// instance identifies scenes by. ReadHeld reads the instance's entry for one scene by its
// identifier; Relocate moves that entry to the folder the run built for it. WaitForCatalogue holds
// the run while the instance is still reading the entity's catalogue, which is where its entries
// come from.
internal sealed record EntityLinkAiming(
    MetadataSource Source,
    ReflectOwnedAiming Link,
    TreeAiming Tree,
    Func<string, CancellationToken, Task<SceneOnInstance>> ReadHeld,
    Func<SceneOnInstance, EntityPlacement, CancellationToken, Task<TreeRelocation>> Relocate,
    Func<OwnedFilePlacement, CancellationToken, Task<WhisparrResponse?>> ReadFile,
    Func<MonitoredEntity, IJobProgress?, CancellationToken, Task> WaitForCatalogue);

/// <summary>The reflect-owned job's id and the scene walk one entity's run goes through.</summary>
public static class ReflectOwnedJob
{
    public const string JobId = "reflect-owned";

    /// <summary>The job that links the files a Cove library scan added.</summary>
    public const string AddedFilesJobId = "link-added-files";

    internal const string MoreAddedFilesLeftSentence =
        "Cove added more files than one run takes. The run after each later scan takes the next "
        + "ones.";

    // Names no scene: the line is durable. The mark stays before the page, so the files are not
    // lost to a Whisparr that did not answer.
    internal const string AddedFilesUnreadSentence =
        "Whisparr's answer about some scenes could not be read, so the job stopped. The run after "
        + "the next scan tries their files again.";

    // Names no file, folder or site: the line is durable and must not grow with the library.
    internal const string LeftUnderAnotherRootSentence =
        "Some files were not handed to Whisparr: it holds their scene under a different root from "
        + "the files, and nothing was copied.";

    // States that the check was not made, not that nothing was found to hand over. An instance that
    // could not be asked answers the same empty root list as one declaring none, and an import
    // across two roots copies the bytes in full.
    internal const string NoRootToCompareSentence =
        "No files were handed to Whisparr: it declared no root folder, so whether an import would "
        + "copy the data could not be checked.";

    // Names no file: the line is durable and must not grow with the library. A scene reaches this
    // where the instance holds no entry for it, which a scope of new releases only leaves true of
    // every older scene. The run never adds the entry itself, so that choice stands. The run's log
    // line counts these scenes.
    internal const string WithoutAnEntrySentence =
        "Some files were not handed to Whisparr: it holds no entry for the scenes they belong to.";

    // Names no system's settings page: a file reaches this where the library identified its scene
    // in another source, or in none.
    internal const string NoIdentifiedSceneSentence =
        "Files whose scene carries no identifier in the metadata source Whisparr uses were not "
        + "handed to Whisparr.";

    // Names no file and no folder: the line is durable and must not grow with the library. It says
    // what was not done rather than asking for anything, because the files are the reader's and
    // this product removes only the names it wrote itself. A download the product could not place
    // in the library appears here on every run, which is how a reader finds out about it.
    internal const string NamesNotComposedHereSentence =
        "Some files in the folders Whisparr was given were not put there by Cove, so they were "
        + "left alone.";

    // Names no file and no drive: the line is durable. It says nothing was copied because a copy is
    // the act a reader would otherwise take for granted, and a copy is a second set of their bytes.
    internal const string OnAnotherDeviceSentence =
        "Some files were not linked: they are not on the drive Cove keeps their entity's folder "
        + "on, and nothing was copied.";

    // Names no file and no user: the line is durable. It states what the reader has to change,
    // because the refusal is a property of the library's own permissions rather than of any one
    // file, and every file under the same owner meets it.
    internal const string LinksRefusedSentence =
        "Some files were not linked: the filesystem gave Cove no second name for them, and the "
        + "user Cove runs as has to be able to write a file to be given one.";

    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error, so an entity holding files would read as empty.
    internal static Task<ReflectOwnedRun> RunAsync(
        WhisparrEntityKind kind,
        int coveId,
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> aiming,
        IJobProgress? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await aiming(services, ct).ConfigureAwait(false) is not { } aimed)
            {
                return Untaken;
            }

            return await RunOneAsync(services, aimed, kind, coveId, progress, ct)
                .ConfigureAwait(false);
        });
    }

    // Takes an open services rather than opening its own scope: a selection is already inside one
    // elevated to System.
    //
    // The instance's declared roots are read once for the run. A list that could not be
    // established stops the run before a scene is read, because an import made without the
    // comparison copies the bytes in full rather than linking them.
    //
    // Only scenes the instance already holds are handed over: the run reads each entry and never
    // adds one, so a scope that excluded a scene stays in force. A scene's files attach to the
    // entry by the instance's own id for it, never by what the instance parses out of a file name.
    // A scene whose entry could not be moved into its folder attaches nothing, because an entry
    // recorded elsewhere would have its files copied rather than linked.
    internal static async Task<ReflectOwnedRun> RunOneAsync(
        IServiceProvider services,
        EntityLinkAiming aimed,
        WhisparrEntityKind kind,
        int coveId,
        IJobProgress? progress,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(aimed);

        var instanceRoots = await services.GetRequiredService<ReportedRootPort>()
            .ReadAsync(ct).ConfigureAwait(false);
        if (instanceRoots is null)
        {
            return RootsUnread;
        }

        var tally = new LinkTally();
        var scenes = new SceneTreeLinking(
            aimed.Link, instanceRoots, acts: true, aimed.Tree, tally, aimed.ReadFile);
        var entity = new MonitoredEntity(kind, coveId);
        var anyFolder = false;
        var anyScene = false;

        try
        {
            await aimed.WaitForCatalogue(entity, progress, ct).ConfigureAwait(false);

            await foreach (var row in services.GetRequiredService<ILibrarySceneIdentityPort>()
                .SceneIdentitiesByFolder(aimed.Source, [], entity, ct)
                .WithCancellation(ct)
                .ConfigureAwait(false))
            {
                anyFolder = true;
                if (row is not { RemoteId: { } remoteId, Folder: { } folder })
                {
                    continue;
                }

                anyScene = true;
                tally.Add((await HandOverAsync(aimed, scenes, folder, remoteId, ct)
                    .ConfigureAwait(false)).Run);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return tally.Total with { Outcome = ReflectOwnedRunOutcome.Cancelled };
        }

        return anyFolder && !anyScene ? tally.Total with { NoIdentifiedScene = true } : tally.Total;
    }

    // Runs as System for the reason an entity's run does. The scene is placed by the folder its
    // first file sits in, as an entity's run places it. No catalogue read is waited for: the
    // instance already holds the scene's entry or it does not, and the run says which.
    internal static Task<ReflectOwnedRun> RunSceneAsync(
        int coveId,
        string remoteId,
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> aiming,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await aiming(services, ct).ConfigureAwait(false) is not { } aimed)
            {
                return Untaken;
            }

            var instanceRoots = await services.GetRequiredService<ReportedRootPort>()
                .ReadAsync(ct).ConfigureAwait(false);
            if (instanceRoots is null)
            {
                return RootsUnread;
            }

            var folder = await services.GetRequiredService<ILibraryCardIdentityPort>()
                .FolderOfAsync(coveId, ct).ConfigureAwait(false);
            if (folder is null)
            {
                return Untaken;
            }

            var tally = new LinkTally();
            var scenes = new SceneTreeLinking(
                aimed.Link, instanceRoots, acts: true, aimed.Tree, tally, aimed.ReadFile);
            try
            {
                tally.Add((await HandOverAsync(aimed, scenes, folder, remoteId, ct)
                    .ConfigureAwait(false)).Run);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return tally.Total with { Outcome = ReflectOwnedRunOutcome.Cancelled };
            }

            return tally.Total;
        });
    }

    // Runs as System for the reason an entity's run does. Each scene whose file Cove added after the
    // stored mark goes through the hand-over one scene's run gives it, in the order Cove added the
    // files. The mark moves after each page Whisparr answered for in full, so a stop keeps what was
    // linked and the next run starts after it. A file whose scene's answer could not be read stops
    // the run with the mark just before that file, so the next run tries it again. The third run in a
    // row to stop at the same file steps past it with one log line, so one scene Whisparr always
    // fails on does not hold back every file after it. A save that turned the setting off while the
    // run went is not undone: the mark only moves where one is stored. Left is the sentence that
    // says why files after the mark remain, null where none do.
    //
    // After the files, the run hands over the scenes Cove identified since it last read Cove's
    // identifier rows, so a file an earlier run passed with no identifier is linked. It reads up to
    // the last row Cove held at the start of the run. A row added later is left to the run its own
    // video.updated event starts. The first run only records that last row, because its file pass
    // reaches every file added since the setting was turned on.
    //
    // Two saves at once can commit their rows out of number order. So where Cove holds rows the run
    // has not read, it waits after reading the last one, and a lower row still being saved at that
    // moment is there when either pass reads identifiers.
    internal static Task<(ReflectOwnedRun Run, string? Left)> RunAddedFilesAsync(
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> aiming,
        int pageSize,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var options = services.GetRequiredService<OptionsWriting>();
            if ((await options.Store.LoadAsync(ct).ConfigureAwait(false)).LinkAfterScan
                    is not { } after
                || await aiming(services, ct).ConfigureAwait(false) is not { } aimed)
            {
                return (Untaken, null);
            }

            var lastRow = await services.GetRequiredService<ILibraryCardIdentityPort>()
                .LastIdentifierRowAsync(ct).ConfigureAwait(false);
            if (after.IdentifiedAfterRow is null)
            {
                await StartIdentifiedAtAsync(options, lastRow, ct).ConfigureAwait(false);
            }

            var instanceRoots = await services.GetRequiredService<ReportedRootPort>()
                .ReadAsync(ct).ConfigureAwait(false);
            if (instanceRoots is null)
            {
                return (RootsUnread, null);
            }

            var tally = new LinkTally();
            var scenes = new SceneTreeLinking(
                aimed.Link, instanceRoots, acts: true, aimed.Tree, tally, aimed.ReadFile);
            var linking = new AddedFilesLinking(
                services.GetRequiredService<ILibraryCardIdentityPort>(), aimed, scenes, tally, []);

            try
            {
                if (after.IdentifiedAfterRow is not { } readRow || readRow < lastRow)
                {
                    await Task.Delay(
                            IdentifierSaveAllowance, services.GetRequiredService<TimeProvider>(), ct)
                        .ConfigureAwait(false);
                }

                var left = await LinkAddedPagesAsync(services, linking, after, pageSize, ct)
                    .ConfigureAwait(false);
                if (left is not AddedFilesUnreadSentence)
                {
                    left = await LinkIdentifiedPagesAsync(
                            options, linking, after, lastRow, pageSize, ct)
                        .ConfigureAwait(false) ?? left;
                }

                return (tally.Total, left);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return (tally.Total with { Outcome = ReflectOwnedRunOutcome.Cancelled }, null);
            }
        });
    }

    // What both passes of one run share. HandedOver is the videos either has handed over.
    private sealed record AddedFilesLinking(
        ILibraryCardIdentityPort Cards,
        EntityLinkAiming Aimed,
        SceneTreeLinking Scenes,
        LinkTally Tally,
        HashSet<int> HandedOver);

    private static async Task<string?> LinkAddedPagesAsync(
        IServiceProvider services,
        AddedFilesLinking linking,
        LinkAfterScanMark after,
        int pageSize,
        CancellationToken ct)
    {
        var options = services.GetRequiredService<OptionsWriting>();

        for (var page = 0; page < AddedFilePagesPerRun; page++)
        {
            var added = await linking.Cards.FilesAddedAfterAsync(after, pageSize, ct).ConfigureAwait(false);
            if (added.Count == 0)
            {
                return null;
            }

            if (await HandOverPageAsync(linking, added, ct).ConfigureAwait(false) is { } failing)
            {
                if (await StopOrStepPastAsync(services, after, added, failing, ct).ConfigureAwait(false)
                    is not { } steppedPast)
                {
                    return AddedFilesUnreadSentence;
                }

                after = steppedPast;
                continue;
            }

            after = MarkOf(added[^1]);
            await AdvanceMarkAsync(options, after, ct).ConfigureAwait(false);

            if (added.Count < pageSize)
            {
                return null;
            }
        }

        return (await linking.Cards.FilesAddedAfterAsync(after, 1, ct).ConfigureAwait(false)).Count > 0
            ? MoreAddedFilesLeftSentence
            : null;
    }

    // A scene whose answer could not be read counts as refused, and this pass does not try it again.
    private static async Task<string?> LinkIdentifiedPagesAsync(
        OptionsWriting options,
        AddedFilesLinking linking,
        LinkAfterScanMark after,
        int lastRow,
        int pageSize,
        CancellationToken ct)
    {
        var (cards, aimed, scenes, tally, handedOver) = linking;

        for (var page = 0; page < AddedFilePagesPerRun; page++)
        {
            var rows = await cards.IdentifierRowsAfterAsync(after, lastRow, pageSize, ct)
                .ConfigureAwait(false);
            int[] videos = [.. rows.Select(row => row.VideoId).Where(handedOver.Add)];
            foreach (var scene in await cards.ResolveAsync(videos, aimed.Source, ct).ConfigureAwait(false))
            {
                if (await cards.FolderOfAsync(scene.CoveId, ct).ConfigureAwait(false) is { } folder)
                {
                    tally.Add((await HandOverAsync(aimed, scenes, folder, scene.RemoteId, ct)
                        .ConfigureAwait(false)).Run);
                }
            }

            if (rows.Count < pageSize)
            {
                await AdvanceIdentifiedAsync(options, lastRow, ct).ConfigureAwait(false);
                return null;
            }

            after = after with { IdentifiedAfterRow = rows[^1].RowId };
            await AdvanceIdentifiedAsync(options, rows[^1].RowId, ct).ConfigureAwait(false);
        }

        return (await cards.IdentifierRowsAfterAsync(after, lastRow, 1, ct).ConfigureAwait(false)).Count > 0
            ? MoreAddedFilesLeftSentence
            : null;
    }

    // Before the first run the file position is still the moment the setting was turned on.
    private static async Task StartIdentifiedAtAsync(
        OptionsWriting options, int lastRow, CancellationToken ct)
        => await options.Gate.MutateAsync(
            options.Store,
            stored => stored.LinkAfterScan is { IdentifiedAfterRow: null } mark
                ? stored with
                {
                    LinkAfterScan = mark with { IdentifiedAfterRow = lastRow, SinceUtc = mark.AddedAtUtc },
                }
                : stored,
            ct).ConfigureAwait(false);

    // A setting turned off and on again while the run went holds no row, and keeps none.
    private static async Task AdvanceIdentifiedAsync(
        OptionsWriting options, int reachedRow, CancellationToken ct)
        => await options.Gate.MutateAsync(
            options.Store,
            stored => stored.LinkAfterScan is { } mark && mark.IdentifiedAfterRow < reachedRow
                ? stored with { LinkAfterScan = mark with { IdentifiedAfterRow = reachedRow } }
                : stored,
            ct).ConfigureAwait(false);

    private static LinkAfterScanMark MarkOf(AddedVideoFile file)
        => new() { AddedAtUtc = file.AddedAtUtc, FileId = file.FileId };

    // Stores the mark just before the failing file and answers null, or, on the run that reaches
    // the limit at the same file, logs the file and answers the mark just after it.
    private static async Task<LinkAfterScanMark?> StopOrStepPastAsync(
        IServiceProvider services,
        LinkAfterScanMark after,
        IReadOnlyList<AddedVideoFile> added,
        FailingFile failing,
        CancellationToken ct)
    {
        var options = services.GetRequiredService<OptionsWriting>();
        var before = failing.Index == 0 ? after : MarkOf(added[failing.Index - 1]);
        var failedRuns = before == after ? after.FailedRuns + 1 : 1;
        if (failedRuns < FailedRunsBeforeSteppingPast)
        {
            await AdvanceMarkAsync(options, before with { FailedRuns = failedRuns }, ct)
                .ConfigureAwait(false);
            return null;
        }

        var file = added[failing.Index];
        WhisparrSyncLog.AddedFileSteppedPast(
            services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ReflectOwnedJob)),
            file.FileId, file.VideoId!.Value, failing.RemoteId, failedRuns);
        var past = MarkOf(file);
        await AdvanceMarkAsync(options, past, ct).ConfigureAwait(false);
        return past;
    }

    private readonly record struct FailingFile(int Index, string RemoteId);

    // The first file, in the order Cove added them, whose scene's hand-over stopped on an answer
    // that could not be read, with that scene's identifier. No file after it is handed over. A
    // scene with several files is handed over once in a run.
    private static async Task<FailingFile?> HandOverPageAsync(
        AddedFilesLinking linking,
        IReadOnlyList<AddedVideoFile> added,
        CancellationToken ct)
    {
        var (cards, aimed, scenes, tally, handedOver) = linking;
        int[] videos = [.. added
            .Where(file => file.VideoId is not null)
            .Select(file => file.VideoId!.Value)
            .Distinct()];
        var identified = (await cards.ResolveAsync(videos, aimed.Source, ct).ConfigureAwait(false))
            .ToDictionary(scene => scene.CoveId, scene => scene.RemoteId);
        if (identified.Count < videos.Length)
        {
            tally.Add(Untaken with { NoIdentifiedScene = true });
        }

        for (var index = 0; index < added.Count; index++)
        {
            if (added[index].VideoId is not { } videoId
                || !identified.TryGetValue(videoId, out var remoteId)
                || !handedOver.Add(videoId)
                || await cards.FolderOfAsync(videoId, ct).ConfigureAwait(false) is not { } folder)
            {
                continue;
            }

            var (run, unread) = await HandOverAsync(aimed, scenes, folder, remoteId, ct)
                .ConfigureAwait(false);
            tally.Add(run);
            if (unread)
            {
                return new FailingFile(index, remoteId);
            }
        }

        return null;
    }

    // Moves the file position and its count of failed runs, and keeps the rest of the stored mark.
    // A move to the same file keeps a stored count of failed runs, so each failing run can record it.
    private static async Task AdvanceMarkAsync(
        OptionsWriting options, LinkAfterScanMark reached, CancellationToken ct)
        => await options.Gate.MutateAsync(
            options.Store,
            stored => stored.LinkAfterScan is { } mark
                && (mark.AddedAtUtc, mark.FileId).CompareTo((reached.AddedAtUtc, reached.FileId)) <= 0
                ? stored with
                {
                    LinkAfterScan = mark with
                    {
                        AddedAtUtc = reached.AddedAtUtc,
                        FileId = reached.FileId,
                        FailedRuns = reached.FailedRuns,
                    },
                }
                : stored,
            ct).ConfigureAwait(false);

    internal const int FailedRunsBeforeSteppingPast = 3;

    // Longer than Cove takes to save one scene.
    private static readonly TimeSpan IdentifierSaveAllowance = TimeSpan.FromSeconds(2);

    // One run reads at most this many pages, so a scan that added a large share of the library
    // leaves the rest to the runs after the scans that follow it.
    internal const int AddedFilePagesPerRun = 10;

    // What one scene's hand-over adds to the run beyond what the tree linking tallies itself.
    // Unread is a hand-over that stopped because Whisparr's answer about the entry, or about the
    // move, could not be read, which a later try may get past. A refusal Whisparr stated is not.
    private static async Task<(ReflectOwnedRun Run, bool Unread)> HandOverAsync(
        EntityLinkAiming aimed,
        SceneTreeLinking scenes,
        string folder,
        string remoteId,
        CancellationToken ct)
    {
        var held = await aimed.ReadHeld(remoteId, ct).ConfigureAwait(false);
        if (held.State is MissingSceneState.NotAdded)
        {
            return (Untaken with { ScenesWithoutAnEntry = 1 }, false);
        }

        if (held.InstanceId is not { } entityId)
        {
            return (
                Untaken with { FoldersRefused = 1 },
                held.State is MissingSceneState.StatusUnknown);
        }

        var placed = await scenes.PlaceAsync(folder, remoteId, ct).ConfigureAwait(false);
        if (placed.Addressed is not { } addressed)
        {
            return (Untaken, false);
        }

        var relocated = await aimed.Relocate(held, placed.Placement, ct).ConfigureAwait(false);
        if (relocated.Act is not (RelocationAct.AlreadyThere or RelocationAct.Moved))
        {
            return (
                Untaken with { FoldersRefused = 1 },
                relocated is { Act: RelocationAct.Declined, Answer: null or { StatusCode: >= 500 } });
        }

        await scenes.AttachInTreeAsync(addressed, entityId, ct).ConfigureAwait(false);

        return (Untaken, false);
    }

    // Counts, never a list of folders: the line must not grow with the entity, and it would put
    // filesystem paths in a durable place nothing needs them in.
    internal static string SummaryOf(ReflectOwnedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return LineFor(run, run.Outcome == ReflectOwnedRunOutcome.Cancelled);
    }

    // Read by the entity's own enqueued run and by a selection's linking step alike, so a selection
    // cannot report a run in different words from a click.
    // A run that reached the instance for nothing leads with why instead of its counts: two zeros
    // read as a clean pass over every folder.
    internal static string LineFor(ReflectOwnedRun run, bool cancelled)
    {
        ArgumentNullException.ThrowIfNull(run);

        var reasons = ReasonsIn(run);
        var didNothing = run.FilesAttached == 0
            && run.FoldersRefused == 0
            && run.EntitiesGivenAFolder == 0
            && LinkedIn(run) == 0
            && run.LinksRemoved == 0
            && run.LinksWaiting == 0;
        if (didNothing && reasons.Length > 0)
        {
            return cancelled ? reasons + " The run was then stopped." : reasons;
        }

        var counts = CountsIn(run, cancelled);

        return reasons.Length == 0 ? counts : counts + " " + reasons;
    }

    // Linked is a second name in the tree; recorded is Whisparr holding the file against an entry
    // of its own. They are different acts and a run can do either without the other, so they are
    // different figures rather than one word covering both.
    //
    // The recorded pair is always stated, because a run that reached the instance and did nothing
    // is itself a fact a reader acts on. Every other figure is left out where it is zero: a row of
    // zeros says nothing and buries the one figure that is not.
    private static string CountsIn(ReflectOwnedRun run, bool cancelled)
    {
        var counts = Figured(string.Empty, run.EntitiesGivenAFolder, "given a folder of their own");
        counts = Figured(counts, LinkedIn(run), "linked");
        counts += counts.Length == 0 ? string.Empty : ", ";
        counts += string.Create(
            CultureInfo.InvariantCulture,
            $"{run.FilesAttached:N0} recorded by Whisparr, {run.FoldersRefused:N0} refused");
        counts = Figured(counts, run.FilesRefused, "not recorded");
        counts = Figured(counts, run.LinksRemoved, "taken back");
        counts = Figured(counts, run.LinksWaiting, "left until they settle");

        return counts + (cancelled ? ", then stopped." : ".");
    }

    // One figure for a name in place, whether this run made it or found it from an earlier one.
    private static int LinkedIn(ReflectOwnedRun run) => run.LinksMade + run.LinksAlreadyThere;

    // One paragraph, however many sentences the run carries.
    private static string ReasonsIn(ReflectOwnedRun run)
    {
        var linked = run.FilesAttached > 0 || LinkedIn(run) > 0;
        var reasons = Carrying(
            NothingHandedOver(run),
            (run.AddressRefusals ?? []).Count,
            string.Join(
                ' ', (run.AddressRefusals ?? []).Select(refusal => SentenceFor(refusal, linked))));

        foreach (var root in run.RootsWithNoTree ?? [])
        {
            reasons = Carrying(reasons, 1, NoTreeSentence(root, linked));
        }

        reasons = Carrying(reasons, run.EntriesLeftUnderAnotherRoot, LeftUnderAnotherRootSentence);
        reasons = Carrying(reasons, run.LinksOnAnotherDevice, OnAnotherDeviceSentence);
        reasons = Carrying(reasons, run.LinksRefused, LinksRefusedSentence);
        reasons = Carrying(reasons, run.ScenesWithoutAnEntry, WithoutAnEntrySentence);

        return Carrying(reasons, run.NamesNotComposedHere, NamesNotComposedHereSentence);
    }

    // One library root, named once. The roots are few and operator-created, and every entity under
    // one that cannot be written inside meets the same refusal.
    //
    // A refusal naming no root speaks for the whole run only where the run linked nothing. Beside a
    // non-zero count it has to be scoped to what it covers, or it contradicts the figure in front
    // of it.
    internal static string NoTreeSentence(string coveRoot, bool anythingLinked)
    {
        if (!string.IsNullOrWhiteSpace(coveRoot))
        {
            return "Nothing under " + coveRoot + " was given a folder of its own: Cove could not "
                + "write inside that library path.";
        }

        return (anythingLinked ? "Some entities were" : "No entity was")
            + " given a folder of its own: Cove could not write inside the library path they sit "
            + "under.";
    }

    // A figure is carried where it is not zero, and reads as one clause among the counts.
    private static string Figured(string counts, int figure, string what)
    {
        if (figure == 0)
        {
            return counts;
        }

        var clause = string.Create(CultureInfo.InvariantCulture, $"{figure:N0} {what}");

        return counts.Length == 0 ? clause : counts + ", " + clause;
    }

    // Why nothing reached the instance at all, which is a different fact from a share of a run's
    // files being left out, and is stated before any of those.
    private static string NothingHandedOver(ReflectOwnedRun run)
    {
        if (run.RootsCouldNotBeRead)
        {
            return NoRootToCompareSentence;
        }

        return run.NoIdentifiedScene ? NoIdentifiedSceneSentence : string.Empty;
    }

    // One library root, named once, with at most one path tried under it. The roots are few and
    // operator-created; the folders under them grow with the library.
    //
    // A refusal naming no root speaks for the whole run only where the run linked nothing. Beside a
    // non-zero count it has to be scoped to the folders it covers, or it contradicts the figure in
    // front of it: a library run links most of its folders and still carries one of these for every
    // root it could not address.
    internal static string SentenceFor(FolderAddressRefusal refusal, bool anythingLinked)
    {
        ArgumentNullException.ThrowIfNull(refusal);

        if (!string.IsNullOrWhiteSpace(refusal.CoveRoot))
        {
            return "Nothing under " + refusal.CoveRoot + " could be handed to Whisparr: "
                + Because(refusal.Refusal, refusal.Tried.Count > 0 ? refusal.Tried[0] : null);
        }

        var opening = anythingLinked
            ? "Some folders were not handed to Whisparr"
            : "Nothing could be handed to Whisparr";

        return opening + ": "
            + Because(refusal.Refusal, refusal.Tried.Count > 0 ? refusal.Tried[0] : null);
    }

    // A sentence is carried where its count is not zero, and the run's reasons read as one
    // paragraph however many of them there are.
    private static string Carrying(string reasons, int counted, string sentence)
    {
        if (counted == 0)
        {
            return reasons;
        }

        return reasons.Length == 0 ? sentence : reasons + " " + sentence;
    }

    private static string Because(FolderAgreementRefusal refusal, string? tried)
        => refusal switch
        {
            FolderAgreementRefusal.NothingResolved => tried is null
                ? "Whisparr holds nothing at the paths it was asked about."
                : "Whisparr holds nothing at " + tried + ".",
            FolderAgreementRefusal.MoreThanOneResolved => tried is null
                ? "Whisparr holds a file of that size at more than one of the paths asked about."
                : "Whisparr holds a file of that size at more than one of the paths asked about, "
                    + "including " + tried + ".",
            FolderAgreementRefusal.InstanceDeclaresNoRoot
                => "Whisparr declares no root folder to build a path under.",
            FolderAgreementRefusal.NoFileToProbeWith
                => "Cove holds no file under it to establish Whisparr's spelling of it from.",
            FolderAgreementRefusal.ProbeCouldNotBeRead => tried is null
                ? "Whisparr's answer could not be read."
                : "Whisparr's answer about " + tried + " could not be read.",
            FolderAgreementRefusal.FolderUnderNoLibraryRoot
                => "Cove holds these folders under none of its library paths.",
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal),
                refusal,
                "This refusal has no sentence written down for it."),
        };

    // Stands for a run that reached no scene for any reason. A reason a reader can act on rides on
    // the record rather than on this instance.
    internal static ReflectOwnedRun Untaken { get; } =
        new(ReflectOwnedRunOutcome.Completed, 0, 0);

    // The instance's declared roots could not be read, so nothing was handed over: an import made
    // without the comparison copies the bytes in full rather than linking them.
    internal static ReflectOwnedRun RootsUnread { get; } = Untaken with { RootsCouldNotBeRead = true };
}
