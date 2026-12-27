using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Renamer.Contracts;
using Renamer.Jobs;

namespace Renamer.Api;

/// <summary>Where one run of this extension has got to.</summary>
internal static class JobStatusEndpoints
{
    private const string JobStatusRoute = "/job-status/{jobId}";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        routes.MapGet(JobStatusRoute,
            (string jobId, ICurrentPrincipalAccessor principal, JobQueue jobs)
                => JobStatus(jobId, principal, jobs))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerGetJobStatus")
            .WithSummary("Read the status of a job this extension started")
            .WithDescription(
                "Scoped to the caller who started it wherever the host identifies one, which it does not when authentication is turned off. The extension answers this itself because the host's own job route requires unrestricted read, which a scoped account does not have.");
    }

    // Where one of this extension's own runs has got to. Cove gates its job route on unrestricted
    // read, so a scoped account is refused there even for a run it started, and this serves the same
    // few fields under the extension's own check.
    //
    // A job another extension or the host started is reported as not found. Answering forbidden would
    // confirm that id names a real job, which is the fact the host's gate withholds.
    internal static Results<Ok<RenamerJobStatus>, NotFound, ForbiddenProblem> JobStatus(
        string jobId, ICurrentPrincipalAccessor principal, JobQueue jobs)
    {
        if (!RoutePermissions.HasAnyRead(principal))
        {
            return new ForbiddenProblem();
        }

        return jobs.Find(principal.Current, jobId) is { } job
            ? TypedResults.Ok(RenamerJobStatus.From(job))
            : TypedResults.NotFound();
    }
}
