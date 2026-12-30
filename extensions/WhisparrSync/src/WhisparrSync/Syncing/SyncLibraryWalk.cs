using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.ChangedIds;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Diagnostics;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.LinkTree;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Syncing;

/// <summary>
/// Offers every scene of the library to Whisparr and links its files. The rows of the library read
/// are held until the sync ends, for the reason <see cref="LibrarySceneIdentityPort"/> gives.
/// </summary>
internal sealed class SyncLibraryWalk(
    LibrarySceneIdentityPort library,
    SceneTreeLinking scenes,
    ReportedRootPort reportedRoots,
    TreeSweepStep sweep,
    MovedFiles movedFiles,
    DeletedFilesCleanUp deletedFiles,
    ILogger<SyncLibraryWalk> log)
{
    // How many scenes one run names in the log. A wrong setting in Whisparr can refuse a whole library, and
    // Cove's log page keeps only the newest lines.
    internal const int MaxScenesNamed = 100;

    internal async Task<SyncLibraryRun> RunAsync(
        SyncLibraryAim aim, IJobProgress progress, CancellationToken ct)
    {
        // Without the root folders nothing is linked, because an import made without comparing them
        // can copy the files. The scenes are still added.
        var instanceRoots = await reportedRoots.ReadAsync(aim.Target.Whisparr.Instance, ct)
            .ConfigureAwait(false);
        var pass = new LinkPass(aim.Target, instanceRoots ?? [], new LinkTally());
        if (instanceRoots is null)
        {
            pass.Tally.Add(LinkRun.RootsUnread);
        }

        var walked = new Walked(
            aim,
            pass,
            new SceneWrites(pass.Whisparr),
            new ReplacedFileLinks(pass, sweep),
            Links: instanceRoots is not null);
        var ending = await RunReport.EndingOfAsync(() => OfferEachAsync(walked, progress, ct), ct)
            .ConfigureAwait(false);

        progress.SetSummary(walked.Ended(ending).ScenesSummary);
        if (ending is RunEnding.Reached)
        {
            if (walked.Links)
            {
                pass.Tally.Add((await movedFiles.MoveAsync(aim.Target, walked.ChangedIds, ct)
                    .ConfigureAwait(false)).OfOldScenes);
            }

            pass.Tally.Add(await deletedFiles
                .RunAsync(aim.Target, readsLinks: true, progress, ct).ConfigureAwait(false));
        }

        // Only here, because the clean-up above resets this.
        if (walked.Replaced.AnImportIsLate)
        {
            deletedFiles.LeaveForTheNextScan();
        }

        var run = walked.Ended(ending);
        progress.SetSummary(run.Summary);
        return run;
    }

    // Cove wants this order: the number of units, the units, and the summary last. It works out no
    // fraction for a job that declares zero, so an empty library declares nothing. It keeps the
    // state of a unit until the unit is disposed.
    //
    // The library is read twice, to count and to offer. One stream answers both, because some of
    // its rules are applied after the query, and a count in the database would differ.
    private async Task OfferEachAsync(Walked walked, IJobProgress progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var total = await Scenes(walked.Aim, ct).CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return;
        }

        // The linking has the last unit, which the job reports.
        progress.DeclareUnitCount(total + 1);

        walked.ChangedIds = await movedFiles.ReadChangedAsync(walked.Aim.Target.Source, ct).ConfigureAwait(false);
        try
        {
            await foreach (var scene in Scenes(walked.Aim, ct).WithCancellation(ct).ConfigureAwait(false))
            {
                ct.ThrowIfCancellationRequested();
                await OfferAsync(walked, scene, total, progress, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            try
            {
                await walked.Writes.SettleAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                await walked.Replaced.SettleAsync(ct).ConfigureAwait(false);
            }
        }
    }

    private async Task OfferAsync(
        Walked walked, LibrarySceneInFolder scene, int total, IJobProgress progress, CancellationToken ct)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture, $"Scene {walked.Scenes.Offered + 1:N0} of {total:N0}");
        using var unit = progress.StartUnit(scene.RemoteId, line);

        var placed = walked.Links && scene.Folder is { } folder
            ? await scenes.PlaceAsync(walked.Pass, folder, scene.RemoteId, onlyFile: null, ct)
                .ConfigureAwait(false)
            : SceneInTree.Nowhere;
        var answered = await RegisterAsync(walked, scene.RemoteId, placed, ct).ConfigureAwait(false);
        walked.Scenes.Record(answered.Registration);
        LogWhereItFailed(walked, scene, answered);
        if (HasOnlyItsOldFileInWhisparr(answered) && placed.Links is { } links)
        {
            // The clean-up counts the links that are the only name of their file.
            walked.Pass.Tally.Add(new LinkRun { LinksWaiting = links.OldLinksWithAnotherName().Count() });
        }

        // The others have no entry in Whisparr that is known to be there.
        if (walked.Aim.AlsoMonitor
            && answered.Registration
                is SceneRegistration.Registered or SceneRegistration.AlreadyHeld or SceneRegistration.Moved)
        {
            await MonitorAsync(walked, scene, answered, ct).ConfigureAwait(false);
        }

        unit.Complete(RegistrationTally.UnitOutcomeOf(answered.Registration), line);
    }

    // A scene with no folder that Whisparr reaches is not named here: the result of the run says why.
    private void LogWhereItFailed(Walked walked, LibrarySceneInFolder scene, SyncRegistration answered)
    {
        if (answered.Registration is not (SceneRegistration.Refused or SceneRegistration.Unanswered))
        {
            return;
        }

        var failed = walked.Scenes[SceneRegistration.Refused] + walked.Scenes[SceneRegistration.Unanswered];
        if (failed > MaxScenesNamed)
        {
            if (failed == MaxScenesNamed + 1)
            {
                WhisparrSyncLog.FurtherSyncedScenesOnlyCounted(log, MaxScenesNamed);
            }

            return;
        }

        var reason = RefusalText.Of(answered.Decided);
        if (answered.Registration is SceneRegistration.Refused)
        {
            WhisparrSyncLog.SyncedSceneRefused(log, scene.RemoteId, scene.VideoId, reason);
        }
        else
        {
            WhisparrSyncLog.SyncedSceneNotConfirmed(log, scene.RemoteId, scene.VideoId, reason);
        }
    }

    private async Task MonitorAsync(
        Walked walked, LibrarySceneInFolder scene, SyncRegistration answered, CancellationToken ct)
    {
        if (WouldBeDownloaded(answered))
        {
            if (scene.Folder is not null)
            {
                walked.Monitoring = walked.Monitoring.Plus(SceneMonitorTally.NotMonitored);
                return;
            }

            // Another video can have the scene under another spelling of the source. The walk comes to the
            // one with the file later, and that one decides and is counted.
            if (await library.HasFileAsync(scene.RemoteId, walked.Aim.Target.Source, ct).ConfigureAwait(false))
            {
                return;
            }
        }

        var written = answered is { Registration: SceneRegistration.Registered, Entry.EntityId: var added }
            ? new WrittenScene(
                SceneRegistration.Registered,
                new SceneWrite(added, scene.RemoteId, SceneSetting.Monitored(true))
                {
                    FollowsImport = answered.FileAttached,
                    NeedsAFileIn = answered.AttachedFrom,
                })
            : await OwnedSceneOffer.MonitorAsync(walked.Aim.Target.Whisparr, scene.RemoteId, answered, ct)
                .ConfigureAwait(false);
        if (written.Unsettled is not { } unsettled)
        {
            Count(written.Registration);
            return;
        }

        walked.Writes.Hold(unsettled, Count);
        if (walked.Writes.IsFull)
        {
            await walked.Writes.SettleAsync(ct).ConfigureAwait(false);
        }

        void Count(SceneRegistration ended)
            => walked.Monitoring = walked.Monitoring.Plus(SceneMonitorTally.For(ended));
    }

    // Whisparr downloads a monitored scene that has no file. A scene that did not get its file in
    // this run is monitored by the sync that attaches it.
    private static bool WouldBeDownloaded(SyncRegistration answered)
        => !answered.FileAttached
            && answered.Held is not ({ HasFile: true } or { State: WhisparrEntityState.Monitored });

    // No other file is recorded or on its way. Whisparr does not have a scene that is excluded or not added.
    private static bool HasOnlyItsOldFileInWhisparr(SyncRegistration answered)
        => answered is { FileAttached: false, FileRecorded: false }
            && answered.Registration is not (SceneRegistration.Excluded or SceneRegistration.NotAdded);

    // The library paths Whisparr reaches come first, so a library it reaches only in part still
    // links something early.
    private IAsyncEnumerable<LibrarySceneInFolder> Scenes(SyncLibraryAim aim, CancellationToken ct)
        => library.SceneIdentitiesByFolder(aim.Target.Source, aim.RootOrder, within: null, ct);

    private async Task<SyncRegistration> RegisterAsync(
        Walked walked, string remoteId, SceneInTree placed, CancellationToken ct)
    {
        var (aim, pass, _, _, _) = walked;

        // Whisparr copies a file it cannot link, so a scene in this library path is not added.
        if (placed.LibraryPathWithNoRootFolder is { } libraryPath)
        {
            pass.Tally.Add(new LinkRun { LibraryPathsWithNoRootFolder = [libraryPath] });
            return await OwnedSceneOffer.OfferAsync(
                pass.Whisparr, aim.RunWide, remoteId, placement: null, ct).ConfigureAwait(false);
        }

        var answered = await OwnedSceneOffer.OfferAsync(
            pass.Whisparr, aim.RunWide, remoteId, placed.Placement, ct).ConfigureAwait(false);

        // A scene with no folder of its own gets its file from a later sync. Whisparr deletes its
        // record of a file when the folder it is told to use holds none.
        if (placed.Addressed is not { HoldsALink: true } addressed)
        {
            return answered;
        }

        if (answered.Registration is SceneRegistration.AlreadyHeld)
        {
            answered = await MovedAsync(pass, remoteId, answered, addressed, ct).ConfigureAwait(false);
        }
        else if (answered.Registration is SceneRegistration.Registered)
        {
            SweepLeftBehind(pass, remoteId, addressed);
        }

        // An entry that did not move can still be at another folder, so it gets no file from this
        // one.
        return answered.Registration is not (SceneRegistration.Refused or SceneRegistration.Unanswered)
            && EntryToAttachTo(answered) is { } entityId
                ? await HandOverAsync(walked, entityId, answered, addressed, ct).ConfigureAwait(false)
                : answered;
    }

    private async Task<SyncRegistration> HandOverAsync(
        Walked walked, int entityId, SyncRegistration answered, AddressedTree addressed, CancellationToken ct)
    {
        var pass = walked.Pass;
        var heldFile = answered.Held is { HasFile: true } row ? row.FileName : null;
        var imported = await FolderImport
            .SceneFolderAsync(pass, addressed, entityId, heldFile, onlyFile: null, countsRecorded: false, ct)
            .ConfigureAwait(false);
        if (imported.RecordedAlready)
        {
            var (removed, stillThere) = sweep.RemoveOldLinks(addressed.Links);
            pass.Tally.Add(new LinkRun { LinksRemoved = removed, LinksWaiting = stillThere });
        }
        else if (imported.Attached && addressed.Links.OldLinks.Count > 0)
        {
            await walked.Replaced.HoldAsync(entityId, addressed.Links, ct).ConfigureAwait(false);
        }

        return answered with
        {
            AttachedFrom = imported.Attached ? addressed.Links : null,
            FileRecorded = imported.RecordedAlready,
            // The file Whisparr records is gone where it neither accepted one nor records one that is here.
            Held = imported.Attached || imported.RecordedAlready || answered.Held is not { } held
                ? answered.Held
                : held with { HasFile = false },
        };
    }

    // Where the add's own refusal said that Whisparr has the scene, one read answers the folder it
    // is recorded at. A move that did not happen is a failure of the scene: Whisparr has it where
    // none of its files are, until a later sync moves it.
    private async Task<SyncRegistration> MovedAsync(
        LinkPass pass,
        string remoteId,
        SyncRegistration answered,
        AddressedTree addressed,
        CancellationToken ct)
    {
        var target = pass.Whisparr;
        var held = answered.Held;
        if (held is null)
        {
            var read = target.Counted(
                await target.Instance.ReadSceneByRemoteIdAsync(remoteId, ct).ConfigureAwait(false));
            if (read.Value is null)
            {
                return SyncRegistration.UnansweredBy(read);
            }

            held = read.Value;
        }

        var relocated = await HeldSceneMover.MoveAsync(target, held, addressed, ct).ConfigureAwait(false);
        if (relocated.Act is RelocationAct.Moved or RelocationAct.AlreadyThere)
        {
            SweepLeftBehind(pass, remoteId, addressed);
        }

        return relocated.Act switch
        {
            RelocationAct.Moved => answered with
            {
                Registration = SceneRegistration.Moved,
                Entry = relocated.Answer?.Value,
                // The file Whisparr recorded was in the folder the scene left.
                Held = held with { HasFile = false },
            },
            RelocationAct.Declined => answered with
            {
                Registration = relocated.Refused ? SceneRegistration.Refused : SceneRegistration.Unanswered,
                Entry = null,
                Decided = relocated.Answer,
            },
            RelocationAct.AlreadyThere or RelocationAct.NothingToCompare => answered with { Held = held },
            _ => throw new UnreachableException(),
        };
    }

    // Only for a scene that Whisparr records at addressed. The clean-up after the walk counts the links
    // that could not be read.
    private void SweepLeftBehind(LinkPass pass, string remoteId, AddressedTree addressed)
    {
        var (removed, stillThere, _) =
            sweep.SweepLeftBehind(remoteId, addressed.EntityFolder, pass.Target.CoveRoots);
        pass.Tally.Add(new LinkRun { LinksRemoved = removed, LinksWaiting = stillThere });
    }

    // A scene Whisparr had already is named by its row. Where the row records a file and does not say which,
    // or not in which folder, nothing shows that the file is gone.
    private static int? EntryToAttachTo(SyncRegistration answered)
        => answered switch
        {
            { Entry: { } entry } => entry.EntityId,
            { Held: { HasFile: false, InstanceId: { } heldId } } => heldId,
            { Held: { HasFile: true, FileName: not null, Path: not null, InstanceId: { } heldId } } => heldId,
            _ => null,
        };

    private sealed record Walked(
        SyncLibraryAim Aim, LinkPass Pass, SceneWrites Writes, ReplacedFileLinks Replaced, bool Links)
    {
        internal RegistrationTally Scenes { get; } = new();

        internal SceneMonitorTally Monitoring { get; set; }

        // Read before the scenes are. Only the videos whose file is still with an old scene, so it does not
        // grow with the library.
        internal IReadOnlySet<(int VideoId, string RemoteId)> ChangedIds { get; set; }
            = new HashSet<(int VideoId, string RemoteId)>();

        internal SyncLibraryRun Ended(RunEnding ending)
            => new(ending, Scenes, Aim.AlsoMonitor ? Monitoring : null, Pass.Tally.Total);
    }
}
