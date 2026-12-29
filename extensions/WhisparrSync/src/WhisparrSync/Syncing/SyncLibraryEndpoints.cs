using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Options;
using WhisparrSync.Setup;

namespace WhisparrSync.Syncing;

internal static class SyncLibraryEndpoints
{
    private const string SyncPreviewRoute = "/sync/preview";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(SyncPreviewRoute, EnqueueSyncPreviewAsync)
            .WithName("WhisparrSyncStartSyncPreview")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapGet(SyncPreviewRoute, ReadSyncPreviewAsync)
            .WithName("WhisparrSyncGetSyncPreview")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost("/sync/run", EnqueueSyncRun)
            .WithName("WhisparrSyncStartSyncRun")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Not exclusive: the count changes nothing, so it must not queue behind another job of this
    // extension. It is refused while a library sync runs, because the sync is still changing what
    // it would count, and counts again when it ends.
    private static async Task<Ok<SyncEnqueued>> EnqueueSyncPreviewAsync(
        JobQueue jobs,
        CredentialPort credentials,
        CancellationToken ct)
    {
        if (SyncRunInFlight(jobs) is not null)
        {
            return TypedResults.Ok(new SyncEnqueued(null, SyncRefusalKind.AlreadyRunning));
        }

        if (await credentials.BindingAsync(ct).ConfigureAwait(false) is null)
        {
            return TypedResults.Ok(new SyncEnqueued(null, SyncRefusalKind.NoInstanceConnected));
        }

        // A press while a count runs follows that one, because the page shows the progress of one count.
        var (jobId, _) = jobs.EnqueueUnless<CountWhatWouldSyncJob>(
            InFlight,
            CountWhatWouldSyncJob.JobId,
            "Count what would sync",
            (job, progress, runCt) => job.RunAsync(progress, runCt),
            exclusive: false);

        return TypedResults.Ok(new SyncEnqueued(jobId, SyncRefusalKind.None));
    }

    // Read off Cove's own job list and not a stored flag, so it answers false the moment the run
    // ends.
    private static async Task<Ok<SyncPreviewRead>> ReadSyncPreviewAsync(
        JobQueue jobs,
        SyncPreviewCache counts,
        OptionsStore options,
        CredentialPort credentials,
        TimeProvider clock,
        CancellationToken ct)
    {
        var sync = SyncRunInFlight(jobs);
        var running = sync is not null;
        var counting = jobs.Find(CountWhatWouldSyncJob.JobId, InFlight) is not null;
        var progress = sync is null ? counts.Counting : SyncProgress.OfSync(sync, clock.GetUtcNow());
        if (await credentials.BindingAsync(ct).ConfigureAwait(false)
            is not { } binding)
        {
            return TypedResults.Ok(
                new SyncPreviewRead(
                    null, SyncRefusalKind.NoInstanceConnected, running, counting, null, false, false, false, progress));
        }

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            new SyncPreviewRead(
                counts.Held(binding.Instance),
                SyncRefusalKind.None,
                running,
                counting,
                stored.Connection?.LastLibrarySyncAtUtc,
                !running && stored.Connection is { LibrarySyncIsUnfinished: true },
                counts.RecountFailed(binding.Instance),
                counts.CountFailed(binding.Instance),
                progress));
    }

    // Not exclusive: a run lasts as long as the library is large, and would hold the user's own
    // scans behind it. A second is refused while the first is pending or running. The held counts
    // are forgotten here and not when the run starts, so the read the page sends straight after
    // cannot answer the counts the run is about to change.
    private static Ok<SyncEnqueued> EnqueueSyncRun(
        SyncRunRequest? request,
        JobQueue jobs,
        SyncPreviewCache counts)
    {
        var alsoMonitor = request?.AlsoMonitor ?? false;

        var (jobId, started) = jobs.EnqueueUnless<SyncLibraryJob>(
            InFlight,
            SyncLibraryJob.JobId,
            "Sync library to Whisparr",
            (job, progress, runCt) => job.RunAsync(alsoMonitor, progress, runCt),
            exclusive: false);
        if (started)
        {
            counts.Forget();
        }

        return TypedResults.Ok(
            new SyncEnqueued(jobId, started ? SyncRefusalKind.None : SyncRefusalKind.AlreadyRunning));
    }

    private static readonly JobStatus[] InFlight = [JobStatus.Pending, JobStatus.Running];

    private static JobInfo? SyncRunInFlight(JobQueue jobs) => jobs.Find(SyncLibraryJob.JobId, InFlight);
}
