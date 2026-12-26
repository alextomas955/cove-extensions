using System.Globalization;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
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
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

// Resolved when the run starts, not when it was enqueued.
internal sealed record ReflectOwnedAiming(
    Func<string, CancellationToken, Task<AddressedFolder>> Address,
    Func<JsonArray, CancellationToken, Task<WhisparrResponse?>> Attach,
    Func<int, CancellationToken, Task<WhisparrResponse?>> ReadRecordedFiles);

// One entity's run, aimed once per run or once per selection. Source is the metadata source the
// instance identifies scenes by. ReadHeld reads the instance's entry for one scene by its
// identifier; Relocate moves that entry to the folder the run built for it. WaitForCatalogue holds
// the run while the instance is still reading the entity's catalogue, which is where its entries
// come from. ListPerformers is the run's last step, which lists in the instance the performers
// credited on the entity's scenes.
internal sealed record EntityLinkAiming(
    MetadataSource Source,
    ReflectOwnedAiming Link,
    TreeAiming Tree,
    Func<string, CancellationToken, Task<SceneOnInstance>> ReadHeld,
    Func<SceneOnInstance, EntityPlacement, CancellationToken, Task<TreeRelocation>> Relocate,
    Func<string, CancellationToken, Task<WhisparrResponse?>> ReadFile,
    Func<MonitoredEntity, IJobProgress?, CancellationToken, Task> WaitForCatalogue,
    Func<MonitoredEntity, CancellationToken, Task<ReflectOwnedRun>> ListPerformers)
{
    // Read between the scenes of an entity's run, which stops once Whisparr stops answering.
    internal UnansweredRequests Unanswered { get; init; } = new();
}

// One scene to hand over. With a file row named, that file alone is linked and imported, in the
// library path it is in.
internal sealed record SceneToLink(int CoveId, string RemoteId, int? FileId = null);

// Why files after the mark remain when one run over the added files ends.
internal enum AddedFilesLeft
{
    // One run stops at its page limit.
    MoreFiles,

    // The run stopped at an answer from the instance that it could not read.
    UnreadAnswer,
}

/// <summary>The reflect-owned job's id and the scene walk one entity's run goes through.</summary>
public static class ReflectOwnedJob
{
    public const string JobId = "reflect-owned";

    /// <summary>The job that links the files a Cove library scan added.</summary>
    public const string AddedFilesJobId = "link-added-files";

    /// <summary>The id of the run over the files Whisparr has just downloaded.</summary>
    public const string DownloadsJobId = "link-new-downloads";

    private const string MoreAddedFilesLeftSentence =
        "Cove added more files than one job takes. The job after each later scan takes the next "
        + "ones.";

    // Names no scene: the line is durable. The mark stays before the file, so the file is not lost
    // to a Whisparr that did not answer.
    private const string AddedFilesUnreadSentence =
        "Whisparr's answer about some scenes could not be read, so the job stopped. The job after "
        + "the next scan tries their files again.";

    // Names no file, folder or site: the line is durable and must not grow with the library.
    internal const string LeftUnderAnotherRootSentence =
        "Some files were not linked: Whisparr has their scene under a different root folder from "
        + "the files. Nothing was copied.";

    // States that the check was not made, not that nothing was found to hand over. An instance that
    // could not be asked answers the same empty root list as one declaring none, and an import
    // across two roots copies the bytes in full.
    internal const string NoRootToCompareSentence =
        "No files were linked: Whisparr has no root folder, so Cove could not check whether an "
        + "import would copy the data.";

    // Names no file: the line is durable and must not grow with the library. A scene reaches this
    // where the instance holds no entry for it, which a scope of new releases only leaves true of
    // every older scene. The run never adds the entry itself, so that choice stands. The run's log
    // line counts these scenes.
    internal const string WithoutAnEntrySentence =
        "Some files were not linked. Whisparr does not have their scenes.";

    // Names no system's settings page: a file reaches this where the library identified its scene
    // in another source, or in none.
    internal const string NoIdentifiedSceneSentence =
        "Some files were not linked. Their videos have no ID from the metadata source Whisparr "
        + "uses.";

    // Names no file and no folder: the line is durable and must not grow with the library. It says
    // what was not done rather than asking for anything, because the files are the reader's and
    // this product removes only the names it wrote itself. A download the product could not place
    // in the library appears here on every run, which is how a reader finds out about it.
    internal const string NamesNotComposedHereSentence =
        "Some files in the folders Whisparr was given were not put there by Cove, so they were "
        + "left alone.";

    // Names no file: the line is durable and must not grow with the library. It covers a file
    // Whisparr read no quality for and a file it gave no answer about.
    internal const string FilesNotReadSentence =
        "Some files were not imported: Whisparr gave no quality for them.";

    // Names no file and no drive: the line is durable. It says nothing was copied because a copy is
    // the act a reader would otherwise take for granted, and a copy is a second set of their bytes.
    internal const string OnAnotherDeviceSentence =
        "Some files were not linked: they are on a different drive from the studio's or "
        + "performer's folder. Nothing was copied.";

    // Says what a reader gets by running it again, because every cause it covers is Whisparr's answer
    // at that moment: a catalogue it could not send, or a write it did not take.
    internal const string PerformersNotAllListedSentence =
        "Cove could not list every performer in Whisparr. The next Link my files run tries again.";

    // Names no file and no user: the line is durable. It states what the reader has to change,
    // because the refusal is a property of the library's own permissions rather than of any one
    // file, and every file under the same owner meets it.
    internal const string LinksRefusedSentence =
        "Some files were not linked: Cove could not create a hard link to them. Give the account "
        + "Cove runs as write access to those files.";

    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error, so an entity holding files would read as empty.
    internal static Task<ReflectOwnedRun> RunAsync(
        WhisparrEntityKind kind,
        int coveId,
        IExtensionServiceScopeFactory scopes,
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
        var anyScene = false;

        try
        {
            await aimed.WaitForCatalogue(entity, progress, ct).ConfigureAwait(false);

            await foreach (var row in services.GetRequiredService<LibrarySceneIdentityPort>()
                .SceneIdentitiesByFolder(aimed.Source, [], entity, ct)
                .WithCancellation(ct)
                .ConfigureAwait(false))
            {
                if (row is not { RemoteId: var remoteId, Folder: { } folder })
                {
                    continue;
                }

                anyScene = true;
                aimed.Unanswered.ThrowIfStopped();
                tally.Add((await HandOverAsync(aimed, scenes, folder, remoteId, ct)
                    .ConfigureAwait(false)).Run);
            }

            tally.Add(await aimed.ListPerformers(entity, ct).ConfigureAwait(false));

            if (!anyScene
                && await services.GetRequiredService<EntityFolderPort>()
                    .FilesOf(kind, coveId).AnyAsync(ct).ConfigureAwait(false))
            {
                tally.Add(Untaken with { NoIdentifiedScene = true });
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return tally.Total with { Outcome = ReflectOwnedRunOutcome.Cancelled };
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return tally.Total with { Outcome = ReflectOwnedRunOutcome.StoppedAnswering };
        }

        return tally.Total;
    }

    // Runs as System for the reason an entity's run does. A scene naming no file is placed by the
    // folder its first file sits in, as an entity's run places it. No catalogue read is waited for: the
    // instance already holds the scene's entry or it does not, and the run says which.
    // answered is told each scene Whisparr's answers settled, and whether Whisparr took its files or
    // already records them in the tree. A scene it is not told of can be tried again.
    internal static Task<ReflectOwnedRun> RunScenesAsync(
        IReadOnlyList<SceneToLink> linking,
        IExtensionServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> aiming,
        Action<SceneToLink, bool> answered,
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

            var cards = services.GetRequiredService<LibraryCardIdentityPort>();
            var total = new LinkTally();
            foreach (var scene in linking)
            {
                var tally = new LinkTally();
                bool isAnswered;
                try
                {
                    aimed.Unanswered.ThrowIfStopped();
                    isAnswered = await LinkSceneAsync(aimed, instanceRoots, cards, scene, tally, ct)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    total.Add(tally.Total);
                    return total.Total with { Outcome = ReflectOwnedRunOutcome.Cancelled };
                }
                catch (WhisparrStoppedAnsweringException)
                {
                    return total.Total with { Outcome = ReflectOwnedRunOutcome.StoppedAnswering };
                }

                total.Add(tally.Total);
                if (isAnswered)
                {
                    answered(scene, tally.Total is { FilesAttached: > 0, FilesRefused: 0 });
                }
            }

            return total.Total;
        });
    }

    // False where Whisparr gave no answer that says what it did with the scene.
    private static async Task<bool> LinkSceneAsync(
        EntityLinkAiming aimed,
        IReadOnlyList<string> instanceRoots,
        LibraryCardIdentityPort cards,
        SceneToLink scene,
        LinkTally tally,
        CancellationToken ct)
    {
        if (await PlaceOfAsync(cards, scene, ct).ConfigureAwait(false) is not { } place)
        {
            return true;
        }

        var tree = place.OnlyFile is { } file
            ? aimed.Tree with { FilesOfScene = (_, _, _) => OneFile(file) }
            : aimed.Tree;
        var scenes = new SceneTreeLinking(
            aimed.Link, instanceRoots, acts: true, tree, tally, aimed.ReadFile);
        var (run, unread) = await HandOverAsync(
                aimed, scenes, place.Folder, scene.RemoteId, ct, place.OnlyFile)
            .ConfigureAwait(false);
        tally.Add(run);
        return unread is null;
    }

    // The folder that decides the library path, and the one file to link where the scene names it.
    private readonly record struct ScenePlace(string Folder, string? OnlyFile);

    // Null where the library no longer has the file, or has none of the scene's.
    private static async Task<ScenePlace?> PlaceOfAsync(
        LibraryCardIdentityPort cards, SceneToLink scene, CancellationToken ct)
    {
        if (scene.FileId is { } fileId)
        {
            return await cards.PlaceOfFileAsync(scene.CoveId, fileId, ct).ConfigureAwait(false) is { } file
                ? new ScenePlace(file.Folder, file.Path)
                : null;
        }

        return await cards.FolderOfAsync(scene.CoveId, ct).ConfigureAwait(false) is { } folder
            ? new ScenePlace(folder, null)
            : null;
    }

    private static async IAsyncEnumerable<string> OneFile(string path)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield return path;
    }

    // Runs as System for the reason an entity's run does. Each scene whose file Cove added after the
    // stored mark goes through the hand-over one scene's run gives it, in the order Cove added the
    // files. The mark moves after each page Whisparr answered for in full, so a stop keeps what was
    // linked and the next run starts after it. A file whose scene's answer could not be read stops
    // the run with the mark just before that file, so the next run tries it again. The run after the
    // third scan to stop at the same scene steps past it with one log line, so one scene Whisparr
    // always fails on does not hold back every file after it. Where Whisparr gave no answer about the
    // library path the file is in, the scans are counted for that path, and the run that steps past
    // it does so for every file under it. afterScan is false for a run that only a video's update
    // started, and such a run adds nothing to that count: many of them can fail within one short
    // outage. A save that turned the setting off while the run went is not undone:
    // the mark only moves where one is stored. Left is why files after the mark remain,
    // null where none do.
    //
    // After the files, the run hands over the scenes Cove identified since it last read Cove's
    // identifier rows, so a file an earlier run passed with no identifier is linked. It reads up to
    // the last row Cove held at the start of the run. A row added later is left to the run its own
    // video.updated event starts. The first run only records that last row, because its file pass
    // reaches every file added since the setting was turned on. A scene whose answer could not be
    // read stops this pass before its row, and is stepped past on the same count, as a file is.
    // readingThrough is told the last row the run reads, before it reads any.
    //
    // Two saves at once can commit their rows out of number order. So where Cove holds rows the run
    // has not read, it waits after reading the last one, and a lower row still being saved at that
    // moment is there when either pass reads identifiers.
    internal static Task<(ReflectOwnedRun Run, AddedFilesLeft? Left)> RunAddedFilesAsync(
        IExtensionServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> aiming,
        int pageSize,
        bool afterScan,
        Action<int> readingThrough,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);
        ArgumentNullException.ThrowIfNull(readingThrough);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var options = services.GetRequiredService<OptionsWriting>();
            if ((await options.Store.LoadAsync(ct).ConfigureAwait(false)).LinkAfterScan
                    is not { } after
                || await aiming(services, ct).ConfigureAwait(false) is not { } aimed)
            {
                return (Untaken, null);
            }

            var lastRow = await services.GetRequiredService<LibraryCardIdentityPort>()
                .LastIdentifierRowAsync(ct).ConfigureAwait(false);
            readingThrough(lastRow);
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
                services.GetRequiredService<LibraryCardIdentityPort>(),
                aimed,
                scenes,
                tally,
                [],
                [],
                afterScan);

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
                if (left is not AddedFilesLeft.UnreadAnswer)
                {
                    left = await LinkIdentifiedPagesAsync(
                            services, linking, after, lastRow, pageSize, ct)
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

    // What both passes of one run share. HandedOver is the videos either has handed over. SteppedPast
    // is what the run no longer stops at, and holds at most what its pages can fail on.
    private sealed record AddedFilesLinking(
        LibraryCardIdentityPort Cards,
        EntityLinkAiming Aimed,
        SceneTreeLinking Scenes,
        LinkTally Tally,
        HashSet<int> HandedOver,
        HashSet<string> SteppedPast,
        bool AfterScan)
    {
        public int FailedRunsAt(FailingScene failing, string? storedUnread, int storedRuns)
            => (failing.Unread == storedUnread ? storedRuns : 0) + (AfterScan ? 1 : 0);
    }

    private static async Task<AddedFilesLeft?> LinkAddedPagesAsync(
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

            if (await HandOverPageAsync(linking, [.. added.Select(file => file.VideoId)], ct)
                .ConfigureAwait(false) is { } failing)
            {
                var before = failing.Index == 0 ? after : MarkOf(added[failing.Index - 1]);
                var failedRuns = linking.FailedRunsAt(failing, after.FailedRemoteId, after.FailedRuns);
                if (!StepsPast(services, linking, failing, failedRuns))
                {
                    await AdvanceMarkAsync(
                            options,
                            before with { FailedRuns = failedRuns, FailedRemoteId = failing.Unread },
                            ct)
                        .ConfigureAwait(false);
                    return AddedFilesLeft.UnreadAnswer;
                }

                after = MarkOf(added[failing.Index]);
                await AdvanceMarkAsync(options, after, ct).ConfigureAwait(false);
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
            ? AddedFilesLeft.MoreFiles
            : null;
    }

    private static async Task<AddedFilesLeft?> LinkIdentifiedPagesAsync(
        IServiceProvider services,
        AddedFilesLinking linking,
        LinkAfterScanMark after,
        int lastRow,
        int pageSize,
        CancellationToken ct)
    {
        var options = services.GetRequiredService<OptionsWriting>();

        for (var page = 0; page < AddedFilePagesPerRun; page++)
        {
            var rows = await linking.Cards.IdentifierRowsAfterAsync(after, lastRow, pageSize, ct)
                .ConfigureAwait(false);
            if (await HandOverPageAsync(linking, [.. rows.Select(row => (int?)row.VideoId)], ct)
                .ConfigureAwait(false) is { } failing)
            {
                var before = failing.Index == 0 ? after : ReadThrough(after, rows[failing.Index - 1].RowId);
                var failedRuns = linking.FailedRunsAt(
                    failing, after.IdentifiedFailedRemoteId, after.IdentifiedFailedRuns);
                if (!StepsPast(services, linking, failing, failedRuns))
                {
                    await AdvanceIdentifiedAsync(
                            options,
                            before with
                            {
                                IdentifiedFailedRuns = failedRuns,
                                IdentifiedFailedRemoteId = failing.Unread,
                            },
                            ct)
                        .ConfigureAwait(false);
                    return AddedFilesLeft.UnreadAnswer;
                }

                after = ReadThrough(after, rows[failing.Index].RowId);
                await AdvanceIdentifiedAsync(options, after, ct).ConfigureAwait(false);
                continue;
            }

            after = ReadThrough(after, rows.Count < pageSize ? lastRow : rows[^1].RowId);
            await AdvanceIdentifiedAsync(options, after, ct).ConfigureAwait(false);

            if (rows.Count < pageSize)
            {
                return null;
            }
        }

        return (await linking.Cards.IdentifierRowsAfterAsync(after, lastRow, 1, ct).ConfigureAwait(false))
            .Count > 0
            ? AddedFilesLeft.MoreFiles
            : null;
    }

    private static LinkAfterScanMark ReadThrough(LinkAfterScanMark mark, int row)
        => mark with
        {
            IdentifiedAfterRow = row,
            IdentifiedFailedRuns = 0,
            IdentifiedFailedRemoteId = null,
        };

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

    // Moves the row position and its count of failed runs, and keeps the rest of the stored mark. A
    // setting turned off and on again while the run went holds no row, and keeps none.
    private static async Task AdvanceIdentifiedAsync(
        OptionsWriting options, LinkAfterScanMark reached, CancellationToken ct)
        => await options.Gate.MutateAsync(
            options.Store,
            stored => stored.LinkAfterScan is { } mark
                && mark.IdentifiedAfterRow <= reached.IdentifiedAfterRow
                ? stored with
                {
                    LinkAfterScan = mark with
                    {
                        IdentifiedAfterRow = reached.IdentifiedAfterRow,
                        IdentifiedFailedRuns = reached.IdentifiedFailedRuns,
                        IdentifiedFailedRemoteId = reached.IdentifiedFailedRemoteId,
                    },
                }
                : stored,
            ct).ConfigureAwait(false);

    private static LinkAfterScanMark MarkOf(AddedVideoFile file)
        => new() { AddedAtUtc = file.AddedAtUtc, FileId = file.FileId };

    // Logs the scene and answers true on the run that reaches the limit at it.
    private static bool StepsPast(
        IServiceProvider services, AddedFilesLinking linking, FailingScene failing, int failedRuns)
    {
        if (failedRuns < FailedRunsBeforeSteppingPast)
        {
            return false;
        }

        WhisparrSyncLog.AddedFileSteppedPast(
            services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ReflectOwnedJob)),
            failing.VideoId, failing.RemoteId, failedRuns);
        linking.SteppedPast.Add(failing.Unread);
        return true;
    }

    // Unread is what the failed runs are counted for: the scene's identifier, or the library path.
    private readonly record struct FailingScene(int Index, int VideoId, string RemoteId, string Unread);

    // The first entry of the page, in the page's order, whose scene's hand-over stopped on an answer
    // that could not be read. No entry after it is handed over. An entry is the video a file or an
    // identifier row belongs to, so one scene can fill several, and is handed over once in a run.
    private static async Task<FailingScene?> HandOverPageAsync(
        AddedFilesLinking linking,
        IReadOnlyList<int?> page,
        CancellationToken ct)
    {
        var (cards, aimed, scenes, tally, handedOver, steppedPast, _) = linking;
        int[] videos = [.. page.OfType<int>().Distinct()];
        var identified = (await cards.ResolveAsync(videos, aimed.Source, ct).ConfigureAwait(false))
            .ToDictionary(scene => scene.CoveId, scene => scene.RemoteId);
        if (identified.Count < videos.Length)
        {
            tally.Add(Untaken with { NoIdentifiedScene = true });
        }

        for (var index = 0; index < page.Count; index++)
        {
            if (page[index] is not { } videoId
                || !identified.TryGetValue(videoId, out var remoteId)
                || !handedOver.Add(videoId)
                || await cards.FolderOfAsync(videoId, ct).ConfigureAwait(false) is not { } folder)
            {
                continue;
            }

            var (run, unread) = await HandOverAsync(aimed, scenes, folder, remoteId, ct)
                .ConfigureAwait(false);
            tally.Add(run);
            if (unread is { } failed && !steppedPast.Contains(failed))
            {
                return new FailingScene(index, videoId, remoteId, failed);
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
                        FailedRemoteId = reached.FailedRemoteId,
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
    // Unread is set where Whisparr's answer about the entry, the folder, the move, a file or the
    // import could not be read, which a later try may get past. A refusal Whisparr stated is not. It
    // is the library path where the answer missing was about that path, which every scene in it
    // shares, and the scene's identifier otherwise. onlyFile is the one library file to import.
    private static async Task<(ReflectOwnedRun Run, string? Unread)> HandOverAsync(
        EntityLinkAiming aimed,
        SceneTreeLinking scenes,
        string folder,
        string remoteId,
        CancellationToken ct,
        string? onlyFile = null)
    {
        var held = await aimed.ReadHeld(remoteId, ct).ConfigureAwait(false);
        if (held.State is MissingSceneState.NotAdded)
        {
            return (Untaken with { ScenesWithoutAnEntry = 1 }, null);
        }

        if (held.InstanceId is not { } entityId)
        {
            return (
                Untaken with { FoldersRefused = 1 },
                held.State is MissingSceneState.StatusUnknown ? remoteId : null);
        }

        var placed = await scenes.PlaceAsync(folder, remoteId, ct).ConfigureAwait(false);
        if (placed.Addressed is not { } addressed)
        {
            return (
                Untaken with { LibraryPathsWithNoRootFolder = placed.LibraryPathsWithNoRootFolder },
                placed.Unread
                    ? PathText.MostSpecificRoot(folder, aimed.Tree.CoveRoots)
                    : null);
        }

        // Whisparr deletes its record of a file when the folder it is told to use holds none, so an
        // entry is not moved to a folder with no link in it.
        if (!addressed.HoldsALink)
        {
            return (Untaken, null);
        }

        var relocated = await aimed.Relocate(held, placed.Placement, ct).ConfigureAwait(false);
        if (relocated.Act is not (RelocationAct.AlreadyThere or RelocationAct.Moved))
        {
            return (
                Untaken with { FoldersRefused = 1 },
                relocated.Act is RelocationAct.Declined
                    && WhisparrResponse.NotAnswered(relocated.Answer)
                        ? remoteId
                        : null);
        }

        // Read before the move, so it names a file in this folder only where nothing moved.
        var heldFile = relocated.Act is RelocationAct.AlreadyThere ? held.FileName : null;
        var unread = await scenes.AttachInTreeAsync(addressed, entityId, heldFile, onlyFile, ct)
            .ConfigureAwait(false);

        return (Untaken, unread ? remoteId : null);
    }

    // Counts, never a list of folders: the line must not grow with the entity, and it would put
    // filesystem paths in a durable place nothing needs them in.
    internal static string SummaryOf(ReflectOwnedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return LineFor(run);
    }

    internal static string SummaryOf(ReflectOwnedRun run, AddedFilesLeft? left)
        => SummaryOf(run) + left switch
        {
            null => string.Empty,
            AddedFilesLeft.MoreFiles => " " + MoreAddedFilesLeftSentence,
            AddedFilesLeft.UnreadAnswer => " " + AddedFilesUnreadSentence,
            _ => throw new ArgumentOutOfRangeException(
                nameof(left), left, "This reason has no sentence written down for it."),
        };

    // Read by the entity's own enqueued run and by a selection's linking step alike, so a selection
    // cannot report a run in different words from a click.
    // A run that reached the instance for nothing leads with why instead of its counts: two zeros
    // read as a clean pass over every folder.
    internal static string LineFor(ReflectOwnedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var reasons = ReasonsIn(run);
        var didNothing = run.FilesAttached == 0
            && run.FoldersRefused == 0
            && run.EntitiesGivenAFolder == 0
            && LinkedIn(run) == 0
            && run.LinksRemoved == 0
            && run.LinksWaiting == 0
            && run.PerformersListed == 0;
        if (didNothing && reasons.Length > 0)
        {
            return SummaryCounts.AfterASentence(reasons, EndingOf(run));
        }

        var counts = CountsIn(run);

        return reasons.Length == 0 ? counts : counts + " " + reasons;
    }

    // Linked is a hard link in the tree; imported is Whisparr holding the file against an entry of
    // its own. They are different acts and a run can do either without the other, so they are
    // different figures rather than one word covering both.
    //
    // The imported figure is always stated, because a run that reached the instance and did nothing
    // is itself a fact a reader acts on. Every other figure is left out where it is zero: a row of
    // zeros says nothing and buries the one figure that is not.
    private static string CountsIn(ReflectOwnedRun run)
    {
        var counts = Figured(
            string.Empty, run.EntitiesGivenAFolder, "folder created", "folders created");
        counts = Figured(counts, LinkedIn(run), "file linked", "files linked");
        counts += counts.Length == 0 ? string.Empty : ", ";
        counts += string.Create(
            CultureInfo.InvariantCulture, $"{run.FilesAttached:N0} imported by Whisparr");
        counts = Figured(counts, run.FoldersRefused, "folder refused", "folders refused");
        counts = Figured(counts, run.FilesRefused, "not imported", "not imported");
        counts = Figured(counts, run.LinksRemoved, "link removed", "links removed");
        counts = Figured(
            counts, run.LinksWaiting, "waiting for a later job", "waiting for a later job");
        counts = Figured(
            counts,
            run.PerformersListed,
            "performer listed in Whisparr",
            "performers listed in Whisparr");

        return SummaryCounts.Closed(counts, EndingOf(run));
    }

    private static RunEnding EndingOf(ReflectOwnedRun run)
        => run.Outcome switch
        {
            ReflectOwnedRunOutcome.Cancelled => RunEnding.Cancelled,
            ReflectOwnedRunOutcome.StoppedAnswering => RunEnding.StoppedAnswering,
            _ => RunEnding.Reached,
        };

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

        foreach (var libraryPath in run.LibraryPathsWithNoRootFolder ?? [])
        {
            reasons = Carrying(
                reasons,
                1,
                RunRefusal.SentenceFor(
                    new Refusal(
                        MonitorRefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: libraryPath)));
        }

        reasons = Carrying(reasons, run.EntriesLeftUnderAnotherRoot, LeftUnderAnotherRootSentence);
        reasons = Carrying(reasons, run.LinksOnAnotherDevice, OnAnotherDeviceSentence);
        reasons = Carrying(reasons, run.LinksRefused, LinksRefusedSentence);
        reasons = Carrying(reasons, run.FilesNotRead, FilesNotReadSentence);
        reasons = Carrying(reasons, run.ScenesWithoutAnEntry, WithoutAnEntrySentence);
        reasons = Carrying(
            reasons, run.PerformersNotAllListed ? 1 : 0, PerformersNotAllListedSentence);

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
            return "Nothing under " + coveRoot + " was linked: Cove cannot write inside that library "
                + "path.";
        }

        return (anythingLinked ? "Some files were not linked" : "Nothing was linked")
            + ": Cove cannot write inside the library path they are in.";
    }

    // A figure is carried where it is not zero, and reads as one clause among the counts.
    private static string Figured(string counts, int figure, string one, string many)
    {
        if (figure == 0)
        {
            return counts;
        }

        var clause = string.Create(
            CultureInfo.InvariantCulture, $"{figure:N0} {(figure == 1 ? one : many)}");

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
            return "Nothing under " + refusal.CoveRoot + " was linked: "
                + Because(refusal.Refusal, refusal.Tried.Count > 0 ? refusal.Tried[0] : null);
        }

        var opening = anythingLinked
            ? "Some folders were not linked"
            : "Nothing was linked";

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
                ? "Whisparr has no file of the right size at any path Cove asked about."
                : "Whisparr has no file of the right size at " + tried + ".",
            FolderAgreementRefusal.MoreThanOneResolved => tried is null
                ? "Whisparr has a file of that size at more than one of the paths Cove asked about."
                : "Whisparr has a file of that size at more than one of the paths Cove asked about, "
                    + "including " + tried + ".",
            FolderAgreementRefusal.InstanceDeclaresNoRoot
                => "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
            FolderAgreementRefusal.NoFileToProbeWith
                => "Cove has not scanned a video in that folder yet. Add one video to it and scan the "
                    + "library.",
            FolderAgreementRefusal.ProbeCouldNotBeRead => tried is null
                ? "Cove could not read Whisparr's answer."
                : "Cove could not read Whisparr's answer about " + tried + ".",
            FolderAgreementRefusal.FolderUnderNoLibraryRoot
                => "These folders are not in a Cove library path.",
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal),
                refusal,
                "This refusal has no sentence written down for it."),
        };

    // The counts are the one place the run status can say that a completed run left something undone.
    // Called before the summary, because the host clears a summary when a unit starts.
    internal static void ReportUnfinished(IJobProgress progress)
    {
        using var unit = progress.StartUnit("linking");
        unit.Complete(JobUnitOutcome.Failed);
    }

    // Stands for a run that reached no scene for any reason. A reason a reader can act on rides on
    // the record rather than on this instance.
    internal static ReflectOwnedRun Untaken { get; } =
        new(ReflectOwnedRunOutcome.Completed, 0, 0);

    // The instance's declared roots could not be read, so nothing was handed over: an import made
    // without the comparison copies the bytes in full rather than linking them.
    internal static ReflectOwnedRun RootsUnread { get; } = Untaken with { RootsCouldNotBeRead = true };
}
