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

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Every run this extension enqueues, whichever route started it.
    private static void MapJobStatusEndpoints(IEndpointRouteBuilder endpoints)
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

        // A job outside this extension's prefix is answered not found, not forbidden: forbidden
        // would confirm the id names a real job, which is what the host's gate withholds.
        var job = jobs.GetJob(jobId);
        return job is null || !job.Type.StartsWith(extension.JobTypePrefix, StringComparison.Ordinal)
            ? TypedResults.NotFound()
            : TypedResults.Ok(BulkJobStatus.From(job));
    }
}
