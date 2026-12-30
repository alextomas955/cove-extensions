using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Diagnostics;
using WhisparrSync.Jobs;
using WhisparrSync.LinkTree;
using WhisparrSync.Setup;

namespace WhisparrSync.Deleting;

/// <summary>
/// Starts the job that tells Whisparr of deleted files and takes back their links. Cove names a
/// deleted video only after its rows are gone, so the job looks for what the video left and not for
/// the video. One job still waiting to start therefore covers every video deleted before it.
/// </summary>
internal sealed class DeletedFilesQueue(
    JobQueue jobs,
    SetupReadingHold setup,
    DeletedFilesState state,
    IExtensionServiceScopeFactory scopes,
    ILogger<DeletedFilesQueue> log)
{
    /// <summary>Before Cove reports the first change to a video.</summary>
    /// <remarks>Never fails, because Cove turns off an extension whose start fails.</remarks>
    internal Task StartingAsync(CancellationToken ct)
        => Containment.RunAsync(
            () => RunAsSystem.RunInSystemScopeAsync(
                scopes, services => services.GetRequiredService<DownloadedScenePort>().NoteFilesInCoveAsync(ct)),
            WhisparrSyncLog.FilesInCoveNotNoted,
            log,
            ct);

    internal Task VideoSavedAsync(int videoId, CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(
            scopes, services => services.GetRequiredService<DownloadedScenePort>().VideoSavedAsync(videoId, ct));

    internal async Task VideoDeletedAsync(int videoId, CancellationToken ct)
    {
        state.Leave();
        await RunAsSystem.RunInSystemScopeAsync(
            scopes, services => services.GetRequiredService<DeletedDownloads>().VideoDeletedAsync(videoId, ct))
            .ConfigureAwait(false);

        // Cove reports the videos of a large delete one by one, and each would start a job that ends at
        // the same refusal. The next scan starts one for all of them.
        if (!setup.HeldNotReady)
        {
            await StartAsync(videoId, readsLinks: !state.Rests, ct).ConfigureAwait(false);
        }
    }

    internal Task ScanEndedAsync(CancellationToken ct)
        => state.Left ? StartAsync(videoId: null, readsLinks: true, ct) : Task.CompletedTask;

    // The job reads the setup itself. A held reading can be older than the scan, and a fresh one would
    // make the scan wait for Whisparr.
    private async Task StartAsync(int? videoId, bool readsLinks, CancellationToken ct)
    {
        if (jobs.Find(CleanUpDeletedFilesJob.JobId, JobStatus.Pending) is not null)
        {
            return;
        }

        await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await services.GetRequiredService<CredentialPort>().BindingAsync(ct).ConfigureAwait(false) is null)
            {
                return;
            }

            var hasLinks = readsLinks && services.GetRequiredService<TreeSweepStep>().Folders(ct).Any();
            if (!hasLinks
                && !await services.GetRequiredService<DownloadedScenePort>().AnyDeletedAsync(videoId, ct)
                    .ConfigureAwait(false))
            {
                return;
            }

            jobs.EnqueueUnless<CleanUpDeletedFilesJob>(
                [JobStatus.Pending],
                CleanUpDeletedFilesJob.JobId,
                "Clean up after deleted files",
                (job, progress, token) => job.RunAsync(readsLinks, progress, token),
                exclusive: true);
        }).ConfigureAwait(false);
    }
}
