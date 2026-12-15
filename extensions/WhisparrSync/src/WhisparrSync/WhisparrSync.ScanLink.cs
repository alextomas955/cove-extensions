using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // How many added files one page of a run reads. Settable so a case can reach the run's page
    // limit without seeding a thousand files.
    internal int AddedFilesPageSize { get; set; } = 100;

    /// <summary>Enqueues the run that links the files this scan added, where that setting is on.</summary>
    /// <remarks>
    /// The host calls this inside its own scan job, after the scan has saved what it found, and
    /// logs a throw as the participant failing. Nothing here reaches Whisparr: the run is a job of
    /// its own, exclusive, so it starts once the scan has ended. A run still waiting to start reads
    /// the stored mark when it does, so it covers this scan's files and no second one is enqueued.
    /// A scan that left no file after the mark enqueues nothing. That check reads as System, as the
    /// run does, so it sees the files the run would read.
    /// </remarks>
    public override async Task ScanAsync(ScanContext context, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var services = context.Services;
        var stored = await services.GetRequiredService<OptionsStore>().LoadAsync(ct)
            .ConfigureAwait(false);
        if (stored.LinkFilesAddedAfterUtc is not { } mark)
        {
            return;
        }

        var (jobs, scopes) = services.GetRequiredService<BackgroundWork>();
        var type = OwnJobTypePrefix + ReflectOwnedJob.AddedFilesJobId;
        if (jobs.GetAllJobs().Any(job =>
                string.Equals(job.Type, type, StringComparison.Ordinal)
                && job.Status is JobStatus.Pending))
        {
            return;
        }

        var anyAdded = await RunAsSystem.RunInSystemScopeAsync(scopes, async scoped
                => (await scoped.GetRequiredService<ILibraryCardIdentityPort>()
                    .FilesAddedAfterAsync(mark, 1, ct).ConfigureAwait(false)).Count > 0)
            .ConfigureAwait(false);
        if (!anyAdded)
        {
            return;
        }

        jobs.Enqueue(
            type,
            $"[{Name}] Link the files a Cove scan added",
            (progress, runCt) => RunAddedFilesLinkAsync(scopes, progress, runCt),
            exclusive: true);
    }
}
