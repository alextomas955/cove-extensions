using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Jobs;
using WhisparrSync.Options;
using WhisparrSync.Setup;

namespace WhisparrSync.Linking;

/// <summary>Starts the job that links the files Cove added.</summary>
/// <remarks>
/// A job still waiting to start reads the stored position when it does, so it covers what came since and
/// no second one is enqueued.
/// </remarks>
internal sealed class AddedFilesLinkQueue(
    JobQueue jobs, SetupReadingHold setup, AddedFilesLinkState state, IExtensionServiceScopeFactory scopes)
{
    // Only a held setup reading is consulted: a fresh one would make the scan wait for Whisparr. The
    // position does not move meanwhile, so the first scan after the setup is ready covers every file added
    // since.
    internal Task ScanEndedAsync(CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await services.GetRequiredService<AddedFilesPosition>().ReadAsync(ct).ConfigureAwait(false)
                    is not { } mark
                || setup.HeldNotReady)
            {
                return;
            }

            if (IsWaiting())
            {
                state.ScanAsked();
            }
            else if (await services.GetRequiredService<AddedFilesReader>().AnyAfterAsync(mark, ct)
                .ConfigureAwait(false))
            {
                state.ScanAsked();
                Enqueue();
            }
        });

    // Cove reports a saved video after an identify job or the Tagger has saved an identifier, and after any
    // other save. Only a video with an identifier row no run has read, and with a file added since the
    // setting was turned on, starts the job. A job going now reads the rows up to the one it took as its
    // last, so another save of a video it is linking starts nothing.
    internal Task VideoSavedAsync(int coveId, CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            // Read before the stored position: a run that ends in between has stored the rows it read.
            var readsThrough = state.ReadsThrough;
            if (await services.GetRequiredService<AddedFilesPosition>().ReadAsync(ct).ConfigureAwait(false)
                is not { } mark)
            {
                return;
            }

            if (mark.Identified?.RowId < readsThrough)
            {
                mark = mark with { Identified = new IdentifierCursor { RowId = readsThrough } };
            }

            if (!IsWaiting()
                && await services.GetRequiredService<AddedFilesReader>().IdentifiedAfterAsync(mark, coveId, ct)
                    .ConfigureAwait(false))
            {
                Enqueue();
            }
        });

    private bool IsWaiting() => jobs.Find(LinkAddedFilesJob.JobId, JobStatus.Pending) is not null;

    private void Enqueue()
        => jobs.EnqueueUnless<LinkAddedFilesJob>(
            [JobStatus.Pending],
            LinkAddedFilesJob.JobId,
            "Link the files a Cove scan added",
            (job, progress, ct) => job.RunAsync(progress, ct),
            exclusive: true);
}
