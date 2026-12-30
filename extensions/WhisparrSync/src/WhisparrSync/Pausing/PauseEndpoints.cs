using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;

namespace WhisparrSync.Pausing;

internal static class PauseEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/downloads/pause", ReadAsync)
            .WithName("WhisparrSyncGetDownloadsPause")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        // The connection alone, because a setup that is not finished does not stop Whisparr from
        // downloading.
        endpoints.MapPost("/downloads/pause", PauseAsync)
            .WithName("WhisparrSyncPauseDownloads")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresConnection()
            .DropsSetupReading();

        endpoints.MapPost("/downloads/resume", ResumeAsync)
            .WithName("WhisparrSyncResumeDownloads")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresConnection()
            .DropsSetupReading();
    }

    private static async Task<Ok<DownloadsPauseView>> ReadAsync(DownloadsPause pause, CancellationToken ct)
        => TypedResults.Ok(await pause.ReadAsync(ct).ConfigureAwait(false));

    private static async Task<Ok<DownloadsPauseResult>> PauseAsync(DownloadsPause pause, CancellationToken ct)
        => TypedResults.Ok(await pause.PauseAsync(ct).ConfigureAwait(false));

    private static async Task<Ok<DownloadsPauseResult>> ResumeAsync(DownloadsPause pause, CancellationToken ct)
        => TypedResults.Ok(await pause.ResumeAsync(ct).ConfigureAwait(false));
}
