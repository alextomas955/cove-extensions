using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // How many added files one page of a run reads. Settable so a case can reach the run's page
    // limit without seeding a thousand files.
    internal int AddedFilesPageSize { get; set; } = 100;

    private readonly Lock _addedFilesLinkGate = new();

    // The last of Cove's identifier rows the run going now reads, 0 while none goes.
    private volatile int _addedFilesLinkReadsThrough;

    // Whether a scan asked for the next run. A run an update enqueued counts as the scan's where the
    // scan found it still waiting to start.
    private bool _addedFilesLinkAfterScan;

    /// <summary>Enqueues the run that links the files this scan added, where that setting is on.</summary>
    /// <remarks>
    /// The host calls this inside its own scan job, after the scan has saved what it found, and
    /// logs a throw as the participant failing. Nothing here reaches Whisparr: the run is a job of
    /// its own, exclusive, so it starts once the scan has ended. A run still waiting to start reads the stored mark when it does, so
    /// it covers this scan's files and no second one is enqueued. A scan that left no file after the
    /// mark, and no scene identified since the last run, enqueues nothing. That check reads as
    /// System, as the run does, so it sees what the run would read.
    /// <para>
    /// Nothing is enqueued while the held setup reading is not ready, because the run would refuse
    /// and send nothing. Only a held reading is consulted: taking one here would make the scan wait
    /// on Whisparr. The stored mark does not move, so the first scan after setup passes enqueues the
    /// run for every file added since.
    /// </para>
    /// </remarks>
    public override async Task ScanAsync(ScanContext context, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var services = context.Services;
        var stored = await services.GetRequiredService<OptionsStore>().LoadAsync(ct)
            .ConfigureAwait(false);
        if (stored.LinkAfterScan is not { } mark)
        {
            return;
        }

        if (services.GetRequiredService<SetupReadingHold>().HeldNotReady)
        {
            return;
        }

        var work = services.GetRequiredService<BackgroundWork>();

        if (AddedFilesLinkPending(work))
        {
            Volatile.Write(ref _addedFilesLinkAfterScan, true);
            return;
        }

        var anyLeft = await RunAsSystem.RunInSystemScopeAsync(work.Scopes, async scoped =>
            {
                var cards = scoped.GetRequiredService<LibraryCardIdentityPort>();
                return (await cards.FilesAddedAfterAsync(mark, 1, ct).ConfigureAwait(false)).Count > 0
                    || (await cards.IdentifierRowsAfterAsync(mark, int.MaxValue, 1, ct)
                        .ConfigureAwait(false)).Count > 0;
            })
            .ConfigureAwait(false);
        if (anyLeft)
        {
            Volatile.Write(ref _addedFilesLinkAfterScan, true);
            EnqueueAddedFilesLink(work);
        }
    }

    // The host raises video.updated after the identify job or the Tagger saves a scene's identifier,
    // and after any other save of a video. Only a video with an identifier row the run has not read,
    // and a file added since the setting was turned on, enqueues the run. A run already waiting to
    // start reads that row, so a bulk identify costs one run and each of its later events one look at
    // the job list. A run already going reads the rows up to the one it took as its last, so another
    // save of a video it is linking enqueues nothing. The host logs a throw as this extension
    // failing to handle the event.
    protected override void DefineEventHandlers()
        => OnUpdated("video", (updated, ct) => LinkIdentifiedSceneAsync(updated.EntityId, ct));

    private Task LinkIdentifiedSceneAsync(int coveId, CancellationToken ct)
        => RunAsSystem.RunInSystemScopeAsync(_scopes!, async services =>
        {
            // Read before the stored mark: a run that ends in between has stored the rows it read.
            var readsThrough = _addedFilesLinkReadsThrough;
            if ((await services.GetRequiredService<OptionsStore>().LoadAsync(ct).ConfigureAwait(false))
                .LinkAfterScan is not { } mark)
            {
                return;
            }

            if (mark.IdentifiedAfterRow < readsThrough)
            {
                mark = mark with { IdentifiedAfterRow = readsThrough };
            }

            var work = services.GetRequiredService<BackgroundWork>();
            if (!AddedFilesLinkPending(work)
                && await services.GetRequiredService<LibraryCardIdentityPort>()
                    .IdentifiedAfterAsync(mark, coveId, ct).ConfigureAwait(false))
            {
                EnqueueAddedFilesLink(work);
            }
        });

    private bool AddedFilesLinkPending(BackgroundWork work)
        => HasPendingJob(work.Jobs, ReflectOwnedJob.AddedFilesJobId);

    private bool HasPendingJob(IJobService jobs, string jobId)
        => jobs.GetAllJobs().Any(job =>
            string.Equals(job.Type, Identity.JobTypePrefix + jobId, StringComparison.Ordinal)
            && job.Status is JobStatus.Pending);

    // The host dispatches events at the same time as each other, so the check and the enqueue are one
    // step here.
    private void EnqueueAddedFilesLink(BackgroundWork work)
    {
        lock (_addedFilesLinkGate)
        {
            if (AddedFilesLinkPending(work))
            {
                return;
            }

            work.Jobs.Enqueue(
                Identity.JobTypePrefix + ReflectOwnedJob.AddedFilesJobId,
                $"[{Name}] Link the files a Cove scan added",
                (progress, runCt) => RunAddedFilesLinkAsync(work.Scopes, progress, runCt),
                exclusive: true);
        }
    }
}
