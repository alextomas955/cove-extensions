using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Setup;

namespace WhisparrSync.Library;

/// <summary>The routes of the library sync.</summary>
internal static class SyncLibraryEndpoints
{
    private const string SyncPreviewRoute = "/sync/preview";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(SyncPreviewRoute,
            (ICurrentPrincipalAccessor principal, JobQueue jobs,
             CredentialPort credentials,
             CancellationToken ct)
                => EnqueueSyncPreviewAsync(
                    principal, jobs, credentials, ct))
            .WithName("WhisparrSyncStartSyncPreview")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapGet(SyncPreviewRoute,
            (ICurrentPrincipalAccessor principal, JobQueue jobs, SyncPreviewCache counts,
             OptionsStore options, CredentialPort credentials,
             CancellationToken ct)
                => ReadSyncPreviewAsync(
                    principal, jobs, counts, options, credentials, ct))
            .WithName("WhisparrSyncGetSyncPreview")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost("/sync/run",
            (SyncRunRequest? request, ICurrentPrincipalAccessor principal, JobQueue jobs,
             SyncPreviewCache counts)
                => EnqueueSyncRun(request, principal, jobs, counts))
            .WithName("WhisparrSyncStartSyncRun")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Enqueued non-exclusive. The count creates nothing and changes nothing, and it must not queue
    // behind an unrelated run this extension made exclusive. It is refused while a library run is
    // in flight: the run counts again when it ends, and a count taken part way describes a library
    // the run is still changing. The refusal carries no job id, because the running job is not a
    // count the page could wait on.
    private static async Task<Results<Ok<SyncEnqueued>, ForbiddenProblem>> EnqueueSyncPreviewAsync(
        ICurrentPrincipalAccessor principal,
        JobQueue jobs,
        CredentialPort credentials,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (SyncRunInFlight(jobs) is not null)
        {
            return TypedResults.Ok(new SyncEnqueued(null, SyncRefusalKind.AlreadyRunning));
        }

        var refused = await SyncRefusalFor(credentials, ct).ConfigureAwait(false);
        if (refused is not SyncRefusalKind.None)
        {
            return TypedResults.Ok(new SyncEnqueued(null, refused));
        }

        var started = jobs.Enqueue<CountWhatWouldSyncJob>(
            SyncPreviewJob.JobId,
            "Count what would sync",
            (job, progress, runCt) => job.RunAsync(progress, runCt),
            exclusive: false);

        return TypedResults.Ok(new SyncEnqueued(started, SyncRefusalKind.None));
    }

    // Whether a run is in flight is derived from the host's own job list rather than from a stored
    // flag, so it answers false the moment the run ends.
    private static async Task<Results<Ok<SyncPreviewRead>, ForbiddenProblem>> ReadSyncPreviewAsync(
        ICurrentPrincipalAccessor principal,
        JobQueue jobs,
        SyncPreviewCache counts,
        OptionsStore options,
        CredentialPort credentials,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        var running = SyncRunInFlight(jobs) is not null;
        if (await credentials.BindingAsync(ct).ConfigureAwait(false)
            is not { } binding)
        {
            return TypedResults.Ok(
                new SyncPreviewRead(
                    null, SyncRefusalKind.NoInstanceConnected, running, null, false));
        }

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            new SyncPreviewRead(
                counts.Held(binding.Instance),
                SyncRefusalKind.None,
                running,
                stored.Connection?.LastLibrarySyncAtUtc,
                counts.RecountFailed(binding.Instance)));
    }

    // Non-exclusive: a run lasts as long as the library is large and would hold the reader's own
    // scans and refreshes behind it. A second is refused while the first is pending or running,
    // read from the host's job list, which answers false the moment a run ends and empties on a
    // restart. The held counts are forgotten here rather than when the run starts, so the read
    // the page sends straight after the enqueue cannot answer the counts the run is about to change.
    private static Results<Ok<SyncEnqueued>, ForbiddenProblem> EnqueueSyncRun(
        SyncRunRequest? request,
        ICurrentPrincipalAccessor principal,
        JobQueue jobs,
        SyncPreviewCache counts)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        var alsoMonitor = request?.AlsoMonitor ?? false;

        var (jobId, started) = jobs.EnqueueUnless<SyncLibraryToWhisparrJob>(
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

    private static async Task<SyncRefusalKind> SyncRefusalFor(
        CredentialPort credentials,
        CancellationToken ct)
        => await credentials.BindingAsync(ct).ConfigureAwait(false) is null
            ? SyncRefusalKind.NoInstanceConnected
            : SyncRefusalKind.None;
}
