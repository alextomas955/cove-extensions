using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Callback;
using WhisparrSync.ChangedIds;
using WhisparrSync.Diagnostics;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Renaming;
using WhisparrSync.Research;

namespace WhisparrSync.Worker;

/// <summary>What this extension does by itself while Cove runs.</summary>
/// <remarks>
/// Every read runs through <see cref="RunAsSystem"/>, because the worker can carry the caller that
/// started it, and Cove hides rows from a caller with fewer permissions and reports no error.
/// <para>
/// Cove does not restart a worker that threw, so an exception let out of a step would stop the
/// reading of Whisparr's history until the extension is reloaded. Every step is contained. The
/// timer wait is not: a failure there is Cove stopping this worker.
/// </para>
/// <para>
/// Passes cannot overlap, because the timer skips a wake rather than queueing it and each step is
/// awaited. Do not detach a call here.
/// </para>
/// </remarks>
internal sealed class BackgroundWorker(
    IExtensionServiceScopeFactory scopes,
    FollowUpScanCoalescer scan,
    ArrivedScenes arrived,
    DownloadsToLink downloads,
    RenamerPresence renamer,
    TimeProvider clock,
    ILogger<BackgroundWorker> log)
{
    // Before every instant the clock can report, so the first wake after a start runs a pass.
    private DateTimeOffset _lastPassStartedAt = DateTimeOffset.MinValue;

    private bool _renamerWasActive;

    private bool _callbackIsReached;

    public async Task RunAsync(TimeSpan wakePeriod, CancellationToken ct)
    {
        try
        {
            using var period = new PeriodicTimer(wakePeriod, clock);
            while (await period.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                await WakeAsync(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Dropped, because a scan started now would reach a Cove that is stopping.
            scan.Drop();
            throw;
        }
    }

    private async Task WakeAsync(CancellationToken ct)
    {
        // Before the batches start, so that a file which came since the start is not scanned twice.
        await StepAsync(
            () => RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<ImportFollowUp>()
                    .ResumeAsync(services.GetRequiredService<CoveLibraryPort>(), ct)),
            WhisparrSyncLog.FollowUpFaulted,
            ct).ConfigureAwait(false);

        // Before the interval test, so the follow-up of a delivery does not wait for the next pass.
        await StepAsync(() => FollowUpAsync(ct), WhisparrSyncLog.FollowUpFaulted, ct).ConfigureAwait(false);
        await StepAsync(
            () => RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<DownloadResearch>().StartAfterScansAsync(ct)),
            WhisparrSyncLog.ResearchFaulted,
            ct).ConfigureAwait(false);
        await arrived.ListPerformersAsync(ct).ConfigureAwait(false);
        await StepAsync(
            () =>
            {
                downloads.StartLinking();
                return Task.CompletedTask;
            },
            WhisparrSyncLog.FollowUpFaulted,
            ct).ConfigureAwait(false);

        var now = clock.GetUtcNow();
        var passIsDue = now - _lastPassStartedAt >= WorkerSchedule.PassInterval;

        // Cove reports no change to the installed extensions, so a Renamer that was just turned on
        // is noticed here. Whisparr is asked only on that wake and with each pass.
        var renamerIsActive = renamer.IsActive();
        var renamerCameOn = renamerIsActive && !_renamerWasActive;
        _renamerWasActive = renamerIsActive;
        if (passIsDue || renamerCameOn)
        {
            await StepAsync(
                () => RunAsSystem.RunInSystemScopeAsync(
                    scopes, services => services.GetRequiredService<WhisparrRenaming>().SettleAsync(ct)),
                WhisparrSyncLog.RenamingFaulted,
                ct).ConfigureAwait(false);
        }

        if (passIsDue)
        {
            _lastPassStartedAt = now;
            await PassAsync(ct).ConfigureAwait(false);
        }
    }

    private async Task PassAsync(CancellationToken ct)
    {
        if (!_callbackIsReached)
        {
            _callbackIsReached = await Containment.RunAsync(
                () => RunAsSystem.RunInSystemScopeAsync(
                    scopes, services => services.GetRequiredService<CallbackRepair>().RunAsync(ct)),
                false,
                WhisparrSyncLog.CallbackRepairFaulted,
                log,
                ct).ConfigureAwait(false);
        }

        await StepAsync(() => downloads.ReadSetupAsync(ct), WhisparrSyncLog.FollowUpFaulted, ct)
            .ConfigureAwait(false);
        await StepAsync(
            () => RunAsSystem.RunInSystemScopeAsync(
                scopes, services => services.GetRequiredService<ChangedIdsQueue>().TryAgainAsync(ct)),
            WhisparrSyncLog.ChangedIdsFaulted,
            ct).ConfigureAwait(false);
        await StepAsync(
            () => RunAsSystem.RunInSystemScopeAsync(
                scopes, services => services.GetRequiredService<BackstopPass>().RunAsync(ct)),
            WhisparrSyncLog.BackstopPassFaulted,
            ct).ConfigureAwait(false);
    }

    // The scope is opened only for a batch that is due, so an idle worker touches no database.
    private async Task FollowUpAsync(CancellationToken ct)
    {
        if (scan.ScanIsDue)
        {
            await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => scan.FlushIfQuietAsync(services.GetRequiredService<CoveLibraryPort>(), ct))
                .ConfigureAwait(false);
        }
    }

    private Task StepAsync(Func<Task> step, Action<ILogger, Exception> report, CancellationToken ct)
        => Containment.RunAsync(step, report, log, ct);
}
