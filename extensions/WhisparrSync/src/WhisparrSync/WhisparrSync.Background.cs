using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Setup;

namespace WhisparrSync;

// IBackgroundExtension is declared here rather than inherited: unlike the data and stateful
// capabilities, FullExtensionBase does not implement it.
public sealed partial class WhisparrSync : IBackgroundExtension
{
    /// <summary>Runs until the host cancels <paramref name="ct"/>.</summary>
    /// <remarks>
    /// Every await takes <paramref name="ct"/>. The host stops this worker by cancelling the token
    /// and then blocking on the returned task, so an await that cannot be cancelled hangs host
    /// shutdown, disable and rebuild rather than failing. The cancellation is rethrown, because the
    /// host's catch for it is conditioned on the token being cancelled.
    /// <para>
    /// Every read in the body runs through <see cref="Cove.Extensions.Shared.RunAsSystem"/>: the
    /// worker carries no principal, and Cove's per-principal query filters answer an anonymous
    /// reader with zero rows and no error.
    /// </para>
    /// <para>
    /// Passes cannot overlap: there is one registration, the timer skips a wake rather than
    /// queueing it, and the pass is awaited inline. A detached call here would break that with
    /// nothing reporting it.
    /// </para>
    /// </remarks>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public async Task RunAsync(IServiceProvider services, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);

        var clock = services.GetRequiredService<TimeProvider>();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var followUp = services.GetRequiredService<ImportFollowUp>();
        var renamer = services.GetRequiredService<RenamerPresence>();

        try
        {
            using var period = new PeriodicTimer(WorkerSchedule.WakePeriod, clock);

            // Before every instant the clock can report, so the first wake after a start runs a pass.
            var lastPassStartedAt = DateTimeOffset.MinValue;

            var renamerWasActive = false;
            var callbackIsReached = false;

            while (await period.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                // Before the interval gate: the live channel's batch is covered whether or not this
                // wake runs a pass, so the follow-up does not wait for the next pass.
                await ContainedAsync(
                    () => FollowUpAsync(scopes, followUp.Scan, ct),
                    WhisparrSyncLog.FollowUpFaulted,
                    ct).ConfigureAwait(false);
                await followUp.Arrived.ListPerformersAsync(ct).ConfigureAwait(false);
                await ContainedAsync(
                    () =>
                    {
                        StartLinkingDownloads(services, scopes, followUp.Renamer);
                        return Task.CompletedTask;
                    },
                    WhisparrSyncLog.FollowUpFaulted,
                    ct).ConfigureAwait(false);

                var now = clock.GetUtcNow();
                var passIsDue = now - lastPassStartedAt >= WorkerSchedule.PassInterval;

                // The host reports no change to the installed extensions, so a Renamer that was just
                // turned on is noticed here. Asking the host sends nothing: Whisparr is asked on that
                // one wake and with each pass.
                var renamerIsActive = renamer.IsActive();
                var renamerCameOn = renamerIsActive && !renamerWasActive;
                renamerWasActive = renamerIsActive;
                if (passIsDue || renamerCameOn)
                {
                    await ContainedAsync(
                        () => RunAsSystem.RunInSystemScopeAsync(
                            scopes, scope => scope.GetRequiredService<WhisparrRenaming>().SettleAsync(ct)),
                        WhisparrSyncLog.RenamingFaulted,
                        ct).ConfigureAwait(false);
                }

                if (!passIsDue)
                {
                    continue;
                }

                lastPassStartedAt = now;
                if (!callbackIsReached)
                {
                    callbackIsReached = await ContainedAsync(
                        () => RunAsSystem.RunInSystemScopeAsync(
                            scopes, scope => scope.GetRequiredService<CallbackRepair>().RunAsync(ct)),
                        false,
                        WhisparrSyncLog.CallbackRepairFaulted,
                        ct).ConfigureAwait(false);
                }

                await ContainedAsync(
                    () => ReadSetupAgainAsync(services, scopes, followUp.Renamer, ct),
                    WhisparrSyncLog.FollowUpFaulted,
                    ct).ConfigureAwait(false);
                await ContainedAsync(
                    () => PassAsync(scopes, ct),
                    WhisparrSyncLog.BackstopPassFaulted,
                    ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Dropped rather than flushed: a scan started after shutdown has begun reaches a host
            // that is stopping. The files are on disk and Cove's own library scan finds them.
            followUp.Scan.Drop();
            throw;
        }
    }

    // The scope is opened only for a batch that is due, so a worker with nothing to cover resolves
    // no host service and touches no database.
    private static async Task FollowUpAsync(
        IServiceScopeFactory scopes, FollowUpScanCoalescer followUp, CancellationToken ct)
    {
        if (!followUp.ScanIsDue)
        {
            return;
        }

        await RunAsSystem.RunInSystemScopeAsync(
            scopes,
            scope => followUp.FlushIfQuietAsync(scope.GetRequiredService<CoveLibraryPort>(), ct))
            .ConfigureAwait(false);
    }

    private static async Task PassAsync(IServiceScopeFactory scopes, CancellationToken ct)
        => await RunAsSystem.RunInSystemScopeAsync(
                scopes, scope => scope.GetRequiredService<BackstopPass>().RunAsync(ct))
            .ConfigureAwait(false);

    // The host treats anything but a cancellation as a fault and does not restart the worker, so
    // an exception let out of the body would stop the backstop until the extension is reloaded.
    // Every call the body makes comes through here. The timer wait stays outside: a failure there
    // is the host stopping this worker and has to reach the cancellation handling.
    private async Task<T> ContainedAsync<T>(
        Func<Task<T>> step, T whenContained, Action<ILogger, Exception> report, CancellationToken ct)
    {
        try
        {
            return await step().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Above the broad catch, so a shutdown classifies as cancelled rather than as a failure.
            // Conditioned on the token: an outbound timeout raises TaskCanceledException, which
            // derives from this, and the only handler a rethrow reaches admits a shutdown alone.
            throw;
        }
#pragma warning disable CA1031 // A step that failed unexpectedly must not take the worker with it.
        catch (Exception failure)
        {
            report(_log, failure);
            return whenContained;
        }
#pragma warning restore CA1031
    }

    private async Task ContainedAsync(
        Func<Task> step, Action<ILogger, Exception> report, CancellationToken ct)
        => await ContainedAsync<object?>(
                async () =>
                {
                    await step().ConfigureAwait(false);
                    return null;
                },
                null,
                report,
                ct)
            .ConfigureAwait(false);
}
