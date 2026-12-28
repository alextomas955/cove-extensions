using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Jobs;
using WhisparrSync.LinkTree;
using WhisparrSync.Setup;

namespace WhisparrSync.Deleting;

/// <summary>
/// Starts the job that takes back the links to deleted files. Cove names a deleted video only after
/// its rows are gone, so the job looks for the links and not for the video. One job still waiting
/// to start therefore covers every video deleted before it.
/// </summary>
internal sealed class DeletedFilesQueue(
    JobQueue jobs, SetupReadingHold setup, DeletedFilesState state, IExtensionServiceScopeFactory scopes)
{
    internal Task VideoDeletedAsync(CancellationToken ct)
    {
        state.Leave();
        return state.Rests ? Task.CompletedTask : StartAsync(ct);
    }

    internal Task ScanEndedAsync(CancellationToken ct) => state.Left ? StartAsync(ct) : Task.CompletedTask;

    // Only a held setup reading is consulted, because a fresh one would make a scan wait for
    // Whisparr.
    private async Task StartAsync(CancellationToken ct)
    {
        if (setup.HeldNotReady || jobs.Find(CleanUpDeletedFilesJob.JobId, JobStatus.Pending) is not null)
        {
            return;
        }

        await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await services.GetRequiredService<CredentialPort>().BindingAsync(ct).ConfigureAwait(false) is null
                || !services.GetRequiredService<TreeSweepStep>().Folders(ct).Any())
            {
                return;
            }

            jobs.EnqueueUnless<CleanUpDeletedFilesJob>(
                [JobStatus.Pending],
                CleanUpDeletedFilesJob.JobId,
                "Clean up after deleted files",
                (job, progress, token) => job.RunAsync(progress, token),
                exclusive: true);
        }).ConfigureAwait(false);
    }
}
