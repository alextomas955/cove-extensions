using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Syncing;

namespace WhisparrSync.Jobs;

internal static class JobStatusEndpoints
{
    // Every run this extension enqueues, whichever route started it.
    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/job-status/{jobId}",
            (string jobId, ICurrentPrincipalAccessor principal, IJobService jobs, ExtensionIdentity extension)
                => BulkJobStatusOf(jobId, principal, jobs, extension))
            .WithName("WhisparrSyncGetJobStatus")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

    // This route exists because Cove gates its own job route on unrestricted read, so a scoped
    // account is refused there even for a run it started itself.
    private static Results<Ok<BulkJobStatus>, NotFound, ForbiddenProblem> BulkJobStatusOf(
        string jobId, ICurrentPrincipalAccessor principal, IJobService jobs, ExtensionIdentity extension)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        // A job the caller may not read is answered not found, not forbidden: forbidden would confirm
        // the id names a real job, which is what the host's gate withholds.
        return ReadableJob(jobId, principal, jobs, extension) is { } job
            ? TypedResults.Ok(BulkJobStatus.From(job))
            : TypedResults.NotFound();
    }

    // A run is readable by the person who started it. The library sync is readable by every caller of
    // this route: a press while one runs is answered with its id, whoever started it, and it reports
    // counts of the whole library.
    private static JobInfo? ReadableJob(
        string jobId, ICurrentPrincipalAccessor principal, IJobService jobs, ExtensionIdentity extension)
    {
        if (jobs.GetJob(jobId) is not { } job
            || !job.Type.StartsWith(extension.JobTypePrefix, StringComparison.Ordinal))
        {
            return null;
        }

        // Cove names no owner where authentication is off. There is one user then.
        return JobOwner.FromPrincipal(principal.Current) is not { } owner
            || job.Type == extension.JobTypePrefix + SyncLibraryJob.JobId
                ? job
                : jobs.GetJobFor(owner, jobId, includeAll: false);
    }
}
