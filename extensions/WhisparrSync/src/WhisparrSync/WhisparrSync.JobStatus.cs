using System.Globalization;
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
using WhisparrSync.Identity;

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

    // How a run over one entity is named in Cove's job list: by the name the library gives it, or by
    // its kind where the library holds no such entity.
    private static async Task<string> OneEntityAsync(
        EntityNamePort names, WhisparrEntityKind kind, int coveId, CancellationToken ct)
    {
        if ((await names.ReadNameAsync(kind, coveId, ct).ConfigureAwait(false))?.Name
            is { Length: > 0 } name)
        {
            return name;
        }

        return kind switch
        {
            WhisparrEntityKind.Studio => "one studio",
            WhisparrEntityKind.Performer => "one performer",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    // How a run over a selection is named in Cove's job list: by how many it holds.
    private static string Selected(int count, string one, string many)
        => count == 1 ? "1 " + one : string.Create(CultureInfo.InvariantCulture, $"{count} {many}");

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
