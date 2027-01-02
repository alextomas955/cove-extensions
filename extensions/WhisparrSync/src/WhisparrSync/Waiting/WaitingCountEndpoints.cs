using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Waiting;

internal static class WaitingCountEndpoints
{
    // Shorter than the limit of a request, because the number of files does not need Whisparr.
    private static readonly TimeSpan LongestWaitWhileFilesWait = TimeSpan.FromSeconds(5);

    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/waiting/count", CountAsync)
            .WithName("WhisparrSyncCountWaiting")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.ReadOrConfigure);

    private static async Task<Ok<WaitingCount>> CountAsync(
        WhisparrTargets targets,
        SetupReadingHold setup,
        OptionsStore options,
        TimeProvider clock,
        CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var refused = stored.InstanceSettings.ImportRefusals;
        var files = refused.Sum(root => root.NewestPaths.Count);
        var hasUnlistedFiles = stored.RecordsContained > 0
            || refused.Exists(root => root.CountSinceLastSuccess > root.NewestPaths.Count);

        var downloads = files > 0 || hasUnlistedFiles
            ? await TimeLimit.WithinAsync(
                LongestWaitWhileFilesWait, clock, wait => DownloadsAsync(targets, setup, wait), ct).ConfigureAwait(false)
            : await DownloadsAsync(targets, setup, ct).ConfigureAwait(false);
        return TypedResults.Ok(new WaitingCount(downloads?.Value, files, hasUnlistedFiles));
    }

    private static async Task<WhisparrAnswer<int?>?> DownloadsAsync(
        WhisparrTargets targets, SetupReadingHold setup, CancellationToken ct)
        => await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
            && !setup.UnreachableAt(instance.Binding.BaseAddress.ToString())
                ? await instance.CountStuckDownloadsAsync(ct).ConfigureAwait(false)
                : null;
}
