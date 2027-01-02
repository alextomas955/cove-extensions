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
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Syncing;

/// <summary>
/// Offers every scene of the library to Whisparr and links its files. The rows of the library read
/// are held until the sync ends, for the reason <see cref="LibrarySceneIdentityPort"/> gives.
/// </summary>
internal sealed class SyncLibraryWalk(
    LibrarySceneIdentityPort library,
    SyncedSceneRegistration registration,
    ScenesMovedTogether together,
    ReportedRootPort reportedRoots,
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
        // Without the root folders nothing is linked, because Whisparr takes a file only in one of them. The
        // scenes are still added.
        var instanceRoots = await reportedRoots.ReadAsync(aim.Target.Whisparr.Instance, ct)
            .ConfigureAwait(false);
        var pass = new LinkPass(aim.Target, instanceRoots ?? [], new LinkTally()) { Progress = progress };
        if (instanceRoots is null)
        {
            pass.Tally.Add(LinkRun.RootsUnread);
        }

        var walked = new Walked(
            aim,
            pass,
            new SceneWrites(pass.Whisparr),
            Links: instanceRoots is not null);

        // Before the scenes are offered, because Whisparr would record one file for two scenes.
        var ending = RunEnding.Reached;
        if (walked.Links)
        {
            var moved = await movedFiles.MoveAsync(aim.Target, progress, ct).ConfigureAwait(false);
            pass.Tally.Add(moved.InASync);
            ending = moved.Whole.Ending;
        }

        if (ending is RunEnding.Reached)
        {
            ending = await RunReport.EndingOfAsync(() => OfferEachAsync(walked, progress, ct), ct)
                .ConfigureAwait(false);
        }

        progress.SetSummary(walked.Ended(ending).ScenesSummary);
        if (ending is RunEnding.Reached)
        {
            pass.Tally.Add(await deletedFiles.RunAsync(aim.Target, progress, ct).ConfigureAwait(false));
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

        var areMoved = false;
        try
        {
            await foreach (var scene in Scenes(walked.Aim, ct).WithCancellation(ct).ConfigureAwait(false))
            {
                ct.ThrowIfCancellationRequested();
                areMoved = areMoved || await together
                    .RunWhereManyAsync(walked.Pass, () => WithAFile(walked.Aim, ct), ct).ConfigureAwait(false);
                await OfferAsync(walked, scene, total, progress, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            await walked.Writes.SettleAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task OfferAsync(
        Walked walked, LibrarySceneInFolder scene, int total, IJobProgress progress, CancellationToken ct)
    {
        var line = string.Create(
            CultureInfo.InvariantCulture, $"Syncing scene {walked.Scenes.Offered + 1:N0} of {total:N0}");
        using var unit = progress.StartUnit(scene.RemoteId, line);

        var answered = await registration
            .RegisterAsync(walked.Aim.RunWide, walked.Pass, scene, walked.Links, ct).ConfigureAwait(false);
        walked.Scenes.Record(answered.Registration);
        LogWhereItFailed(walked, scene, answered);

        // The others have no entry in Whisparr that is known to be there.
        if (walked.Aim.AlsoMonitor
            && answered.Registration is SceneRegistration.Registered or SceneRegistration.AlreadyHeld)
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
                WhisparrSyncLog.FurtherScenesOnlyCounted(log, MaxScenesNamed);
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
                    NeedsFile = answered.AttachedFile,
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

    // The library paths Whisparr reaches come first, so a library it reaches only in part still
    // links something early.
    private IAsyncEnumerable<LibrarySceneInFolder> Scenes(SyncLibraryAim aim, CancellationToken ct)
        => library.SceneIdentitiesByFolder(aim.Target.Source, aim.RootOrder, within: null, ct);

    private IAsyncEnumerable<string> WithAFile(SyncLibraryAim aim, CancellationToken ct)
        => Scenes(aim, ct).Where(scene => scene.Folder is not null).Select(scene => scene.RemoteId);

    private sealed record Walked(SyncLibraryAim Aim, LinkPass Pass, SceneWrites Writes, bool Links)
    {
        internal RegistrationTally Scenes { get; } = new();

        internal SceneMonitorTally Monitoring { get; set; }

        internal SyncLibraryRun Ended(RunEnding ending)
            => new(ending, Aim.Target.Source, Scenes, Aim.AlsoMonitor ? Monitoring : null, Pass.Tally.Total);
    }
}
