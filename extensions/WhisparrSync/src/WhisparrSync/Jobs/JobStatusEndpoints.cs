using Cove.Core.Auth;
using Cove.Core.Interfaces;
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
    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/job-status/{jobId}", BulkJobStatusOf)
            .WithName("WhisparrSyncGetJobStatus")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.UseOrConfigure);

    // Cove's own job route is in no wire document here, so the UI would have no generated type for
    // it, and it also answers for jobs this extension did not start.
    private static Results<Ok<BulkJobStatus>, NotFound> BulkJobStatusOf(
        string jobId,
        ICurrentPrincipalAccessor principal,
        IJobService jobs,
        ExtensionIdentity extension)
    {
        // Not found and not forbidden, because forbidden would confirm that the id names a real
        // job.
        return ReadableJob(jobId, principal, jobs, extension) is { } job
            ? TypedResults.Ok(BulkJobStatus.From(job))
            : TypedResults.NotFound();
    }

    // A run is readable by the user who started it. The library sync and its count are readable by every
    // caller of this route: a press while one runs is answered with its id, whoever started it.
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
            || job.Type == extension.JobTypePrefix + CountWhatWouldSyncJob.JobId
                ? job
                : jobs.GetJobFor(owner, jobId, includeAll: false);
    }
}
