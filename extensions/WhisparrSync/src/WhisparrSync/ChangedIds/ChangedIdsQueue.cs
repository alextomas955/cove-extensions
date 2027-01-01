using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Deleting;
using WhisparrSync.Jobs;
using WhisparrSync.Setup;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// Starts the job that tells Whisparr of changed IDs and of files that were renamed or moved in Cove. The job
/// looks for every changed video, so one that still waits to start covers each video saved before it.
/// </summary>
internal sealed class ChangedIdsQueue(
    JobQueue jobs, SetupReadingHold setup, ChangedIdsState state, IExtensionServiceScopeFactory scopes)
{
    // Cove reports a saved video after any save.
    internal Task VideoSavedAsync(int videoId, CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await AnyAsync(services, videoId, ct).ConfigureAwait(false))
            {
                state.WaitForWhisparr();
                if (!setup.HeldNotReady)
                {
                    _ = await StartWhereChangedAsync(services, videoId, ct).ConfigureAwait(false);
                }
            }
        });

    internal Task ScanEndedAsync(CancellationToken ct)
        => state.Left ? StartForAnyAsync(readsTheSetup: false, ct) : Task.CompletedTask;

    /// <summary>For a change that was made while Whisparr did not answer.</summary>
    internal Task TryAgainAsync(CancellationToken ct)
        => state.WaitsForWhisparr ? StartForAnyAsync(readsTheSetup: true, ct) : Task.CompletedTask;

    private Task StartForAnyAsync(bool readsTheSetup, CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var waited = state.WaitsForWhisparr;
            state.Take();
            var isLeft = true;
            try
            {
                isLeft = await AnyAsync(services, videoId: null, ct).ConfigureAwait(false)
                    && ((readsTheSetup && !(await setup.ReadAsync(ct).ConfigureAwait(false)).View.Ready)
                        || await StartWhereChangedAsync(services, videoId: null, ct).ConfigureAwait(false));
            }
            finally
            {
                if (isLeft && waited)
                {
                    state.WaitForWhisparr();
                }
                else if (isLeft)
                {
                    state.Leave();
                }
            }
        });

    private static async Task<bool> AnyAsync(IServiceProvider services, int? videoId, CancellationToken ct)
        => await services.GetRequiredService<ChangedIdPort>().AnyAsync(videoId, ct).ConfigureAwait(false)
            || await services.GetRequiredService<DownloadedMoviePort>().AnyMovedAsync(videoId, ct)
                .ConfigureAwait(false);

    // Answers false only where no video changed. A save in Cove waits for this. The source is held once
    // Whisparr has locked it, so this asks Whisparr at most until its first add, and the job itself checks
    // the version.
    private async Task<bool> StartWhereChangedAsync(IServiceProvider services, int? videoId, CancellationToken ct)
    {
        if (jobs.Find(MoveFilesToNewScenesJob.JobId, JobStatus.Pending) is not null)
        {
            return true;
        }

        var targets = services.GetRequiredService<WhisparrTargets>();
        if (await targets.StoredAsync(ct).ConfigureAwait(false) is not { } instance
            || (await targets.ReadSourceAsync(instance, ct).ConfigureAwait(false)).Value is not { } source)
        {
            return true;
        }

        if (!await services.GetRequiredService<ChangedIdPort>().ReadAsync(source, videoId, ct)
                .AnyAsync(ct).ConfigureAwait(false)
            && !await services.GetRequiredService<DownloadedMoviePort>().AnyMovedAsync(videoId, ct)
                .ConfigureAwait(false))
        {
            return false;
        }

        jobs.EnqueueUnless<MoveFilesToNewScenesJob>(
            [JobStatus.Pending],
            MoveFilesToNewScenesJob.JobId,
            "Update files in Whisparr",
            (job, progress, token) => job.RunAsync(progress, token),
            exclusive: true);
        return true;
    }
}
