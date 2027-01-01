using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Providers;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.StuckDownloads;

/// <summary>
/// The finished downloads that Whisparr does not import by itself. Whisparr's queue is the list, so
/// nothing is stored here.
/// </summary>
internal static class StuckDownloadEndpoints
{
    internal const int RowsShown = 20;

    // Whisparr's ids are the hash of a torrent or a short id of a usenet client.
    private const int LongestDownloadId = 256;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/downloads/stuck/count", CountAsync)
            .WithName("WhisparrSyncCountStuckDownloads")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        // The names say what was downloaded, and no Cove entity stands behind a row to check the caller
        // against. So the right to read videos is not enough. Only the settings page shows the list.
        endpoints.MapGet("/downloads/stuck", ReadAsync)
            .WithName("WhisparrSyncGetStuckDownloads")
            .RequireCovePermission(PermissionMode.All, RoutePermissions.ReadAndConfigure);

        endpoints.MapGet("/downloads/stuck/import/{sceneId}", ProgressAsync)
            .WithName("WhisparrSyncGetStuckImport")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use);

        // The answer names what was downloaded, as the list does.
        endpoints.MapGet("/downloads/stuck/after-reject", ReadAfterRejectAsync)
            .WithName("WhisparrSyncGetStuckAfterReject")
            .RequireCovePermission(PermissionMode.All, RoutePermissions.ReadAndConfigure);

        endpoints.MapPost("/downloads/stuck/import", ImportAsync)
            .WithName("WhisparrSyncImportStuckDownload")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapPost("/downloads/stuck/reject", RejectAsync)
            .WithName("WhisparrSyncRejectStuckDownload")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        // A route of its own, because it needs one more permission.
        endpoints.MapPost("/downloads/stuck/reject-and-delete", RejectAndDeleteAsync)
            .WithName("WhisparrSyncRejectAndDeleteStuckDownload")
            .RequireCovePermission(PermissionMode.All, RoutePermissions.RemoveDownloads)
            .RequiresSetup();
    }

    private static async Task<Ok<StuckDownloadCount>> CountAsync(WhisparrTargets targets, CancellationToken ct)
        => TypedResults.Ok(new StuckDownloadCount(
            await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
                ? (await instance.CountStuckDownloadsAsync(ct).ConfigureAwait(false)).Value
                : null));

    private static async Task<Ok<StuckDownloadsView>> ReadAsync(
        WhisparrTargets targets,
        ProviderCatalogueSource catalogues,
        ICurrentPrincipalAccessor principal,
        CancellationToken ct)
    {
        var mayDeleteFiles = RoutePermissions.MayRemoveDownloads(principal.Current);
        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(new StuckDownloadsView(null, [], mayDeleteFiles));
        }

        var read = (await target.Instance.ReadStuckDownloadsAsync(RowsShown, ct).ConfigureAwait(false)).Value;
        var source = target.Source is { } known ? catalogues(known) : null;
        return TypedResults.Ok(new StuckDownloadsView(
            read?.Count,
            [.. (read?.First ?? []).Select(row => Shown(row, source, principal.Current))],
            mayDeleteFiles));
    }

    private static StuckDownload Shown(StuckRow row, IProviderCatalogue? source, CovePrincipal? caller)
        => new(
            row.DownloadId,
            row.Name,
            row.RejectableId,
            row is { HeldId: { } id, Scene: { } scene }
                ? new StuckDownloadScene(
                    id,
                    scene.Title,
                    scene.StudioName,
                    scene.ReleaseDate,
                    scene.CoverUrl,
                    [.. scene.Performers.Select(performer => performer.Name)],
                    row.SceneHasFile,
                    source?.SceneAddress(scene.ProviderSceneId),
                    source?.ProviderName)
                : null,
            row.IsNotAScene,
            WhisparrText.MayRead(caller) ? row.Reason : null,
            row.MayImport);

    private static async Task<Results<Ok<StuckAfterReject>, BadRequest>> ReadAfterRejectAsync(
        string downloadId, WhisparrTargets targets, CancellationToken ct)
    {
        if (downloadId is not { Length: > 0 and <= LongestDownloadId })
        {
            return TypedResults.BadRequest();
        }

        return TypedResults.Ok(await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
            ? await instance.ReadAfterRejectAsync(downloadId, ct).ConfigureAwait(false)
            : StuckAfterReject.Unknown);
    }

    // The commands before the scene, so an import that ends between the two reads is seen in the scene.
    private static async Task<Ok<StuckImportProgress>> ProgressAsync(
        int sceneId, WhisparrTargets targets, CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return Now(StuckImportState.NotRead);
        }

        var commands = await instance.ReadSceneRefreshesAsync([sceneId], ct).ConfigureAwait(false);
        if (commands.Value is not { } running)
        {
            return Now(StuckImportState.NotRead);
        }

        if (running.Imports.ContainsKey(sceneId))
        {
            return Now(StuckImportState.Importing);
        }

        return Now((await instance.ReadSceneHasFileAsync(sceneId, ct).ConfigureAwait(false)).Value switch
        {
            true => StuckImportState.Imported,
            false => StuckImportState.NotImported,
            null => StuckImportState.NotRead,
        });

        static Ok<StuckImportProgress> Now(StuckImportState state) => TypedResults.Ok(new StuckImportProgress(state));
    }

    private static async Task<Results<Ok<StuckImportResult>, BadRequest>> ImportAsync(
        StuckImportRequest request,
        WhisparrTargets targets,
        SerialGate<WhisparrInstance> sends,
        ICurrentPrincipalAccessor principal,
        CancellationToken ct)
    {
        if (request is not { DownloadId: { Length: > 0 and <= LongestDownloadId } downloadId, SceneId: { } sceneId and > 0 })
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return TypedResults.Ok(NotSent(RefusalKind.NotConfigured));
        }

        var result = await CheckAndImportAsync(instance, sends, downloadId, sceneId, ct).ConfigureAwait(false);
        return TypedResults.Ok(
            WhisparrText.MayRead(principal.Current) ? result : result with { Objection = null });
    }

    // Everything is read again here, because Whisparr itself checks nothing when it runs the import.
    private static async Task<StuckImportResult> CheckAndImportAsync(
        WhisparrInstance instance,
        SerialGate<WhisparrInstance> sends,
        string downloadId,
        int sceneId,
        CancellationToken ct)
    {
        var queue = await instance.ReadStuckDownloadAsync(downloadId, ct).ConfigureAwait(false);
        if (queue.Value is not { } waiting)
        {
            return NotSent(Refusal.OfUnusableRead(queue));
        }

        if (!CanBeImportedInto(sceneId, waiting))
        {
            return Ended(StuckImportOutcome.NoLongerWaiting);
        }

        var files = await instance.ReadDownloadedFilesAsync(downloadId, ct).ConfigureAwait(false);
        if (files.Value is not { } found)
        {
            return NotSent(Refusal.OfUnusableRead(files));
        }

        if (found.Count > 1)
        {
            return Ended(StuckImportOutcome.SeveralFiles);
        }

        // Before the scene, because Whisparr names none where its objection is that it knows none.
        if (found.Only is { Objections: { Count: > 0 } objections })
        {
            return Ended(StuckImportOutcome.WhisparrObjects) with { Objection = string.Join(' ', objections) };
        }

        if (found.Only is not { Path: not null, Reading: not null, SceneId: { } answered } file)
        {
            return Ended(StuckImportOutcome.FileNotRead);
        }

        if (answered != sceneId)
        {
            return Ended(StuckImportOutcome.NoLongerWaiting);
        }

        return await sends.RunAsync(
                instance,
                (one, token) => ImportIntoEmptySceneAsync(one, downloadId, sceneId, file.Row, token),
                ct)
            .ConfigureAwait(false);
    }

    // Whisparr goes on by itself with a download that is not blocked.
    private static bool CanBeImportedInto(int sceneId, StuckRows waiting)
        => waiting.First is [{ Blocked: true } row] && row.HeldId == sceneId;

    // One at a time, so the second of two imports for one scene finds the command of the first, or its
    // file. The commands before the scene, for the same reason as above.
    private static async Task<StuckImportResult> ImportIntoEmptySceneAsync(
        WhisparrInstance instance, string downloadId, int sceneId, JsonObject file, CancellationToken ct)
    {
        var commands = await instance.ReadSceneRefreshesAsync([sceneId], ct).ConfigureAwait(false);
        if (commands.Value is not { } running)
        {
            return NotSent(Refusal.OfUnusableRead(commands));
        }

        if (running.Imports.ContainsKey(sceneId))
        {
            return Ended(StuckImportOutcome.AlreadyImporting);
        }

        // The user can have rejected the download while Whisparr read its file.
        var queue = await instance.ReadStuckDownloadAsync(downloadId, ct).ConfigureAwait(false);
        if (queue.Value is not { } waiting)
        {
            return NotSent(Refusal.OfUnusableRead(queue));
        }

        if (!CanBeImportedInto(sceneId, waiting))
        {
            return Ended(StuckImportOutcome.NoLongerWaiting);
        }

        // Whisparr would replace that file, and its answers about a waiting download do not show it.
        var scene = await instance.ReadSceneHasFileAsync(sceneId, ct).ConfigureAwait(false);
        if (scene.Value is not { } hasFile)
        {
            return NotSent(Refusal.OfUnusableRead(scene));
        }

        if (hasFile)
        {
            return Ended(StuckImportOutcome.SceneHasFile);
        }

        var sent = await instance.ImportDownloadAsync(downloadId, sceneId, file, ct).ConfigureAwait(false);
        var refusal = Refusal.OfWrite(sent);
        if (refusal is RefusalKind.None)
        {
            return Ended(StuckImportOutcome.Sent);
        }

        // Whisparr can have the command although no answer arrived.
        return NotSent(
            refusal is RefusalKind.DidNotReachWhisparr ? RefusalKind.InstanceDidNotReportTheChange : refusal);
    }

    private static StuckImportResult Ended(StuckImportOutcome outcome) => new(outcome, RefusalKind.None, null);

    private static StuckImportResult NotSent(RefusalKind refusal) => new(StuckImportOutcome.NotSent, refusal, null);

    private static Task<Results<Ok<StuckRejectResult>, BadRequest>> RejectAsync(
        StuckRejectRequest request,
        WhisparrTargets targets,
        SerialGate<WhisparrInstance> sends,
        CancellationToken ct)
        => RejectEitherAsync(request, deleteFiles: false, targets, sends, ct);

    private static Task<Results<Ok<StuckRejectResult>, BadRequest>> RejectAndDeleteAsync(
        StuckRejectRequest request,
        WhisparrTargets targets,
        SerialGate<WhisparrInstance> sends,
        CancellationToken ct)
        => RejectEitherAsync(request, deleteFiles: true, targets, sends, ct);

    private static async Task<Results<Ok<StuckRejectResult>, BadRequest>> RejectEitherAsync(
        StuckRejectRequest request,
        bool deleteFiles,
        WhisparrTargets targets,
        SerialGate<WhisparrInstance> sends,
        CancellationToken ct)
    {
        if (request is not { DownloadId: { Length: > 0 and <= LongestDownloadId } downloadId, HeldId: { } heldId and > 0 })
        {
            return TypedResults.BadRequest();
        }

        // Not beside an import that Cove sends. Whisparr would delete the file under it.
        return TypedResults.Ok(
            await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
                ? await sends.RunAsync(
                        instance,
                        (one, token) => CheckAndRejectAsync(one, downloadId, heldId, deleteFiles, token),
                        ct)
                    .ConfigureAwait(false)
                : NotRejected(RefusalKind.NotConfigured));
    }

    // The commands before the history, so an import that ends between the two reads is seen in the history.
    private static async Task<StuckRejectResult> CheckAndRejectAsync(
        WhisparrInstance instance, string downloadId, int heldId, bool deleteFiles, CancellationToken ct)
    {
        // An import can also be for the scene of the release, where the name of the file fits another one.
        var grab = await instance.ReadNewestGrabAsync(downloadId, ct).ConfigureAwait(false);
        if (grab.Value is not { } grabbed)
        {
            return NotRejected(Refusal.OfUnusableRead(grab));
        }

        int[] scenes = [heldId, .. grabbed.Select(release => release.HeldId)];
        var commands = await instance.ReadSceneRefreshesAsync(scenes, ct).ConfigureAwait(false);
        if (commands.Value is not { } running)
        {
            return NotRejected(Refusal.OfUnusableRead(commands));
        }

        if (scenes.Any(running.Imports.ContainsKey))
        {
            return new(StuckRejectOutcome.Importing, RefusalKind.None);
        }

        var queue = await instance.ReadStuckDownloadAsync(downloadId, ct).ConfigureAwait(false);
        if (queue.Value is not { } waiting)
        {
            return NotRejected(Refusal.OfUnusableRead(queue));
        }

        if (waiting.First is not [{ QueueId: { } queueId } row] || row.RejectableId != heldId)
        {
            return new(StuckRejectOutcome.NoLongerWaiting, RefusalKind.None);
        }

        // Whisparr deletes this record with its scene. It then blocks nothing, and says nothing of that.
        if (grabbed.Count == 0)
        {
            return new(StuckRejectOutcome.NoRecord, RefusalKind.None);
        }

        var history = await instance.ReadWasImportedAsync(downloadId, ct).ConfigureAwait(false);
        if (history.Value is not { } wasImported)
        {
            return NotRejected(Refusal.OfUnusableRead(history));
        }

        // Whisparr would block the release that the scene now has, and delete it from the download client.
        if (wasImported)
        {
            return new(StuckRejectOutcome.NoLongerWaiting, RefusalKind.None);
        }

        var sent = await instance.RejectDownloadAsync(queueId, deleteFiles, ct).ConfigureAwait(false);
        return sent switch
        {
            { Taken: true } => new(StuckRejectOutcome.Rejected, RefusalKind.None),
            { NotFound: true } => new(StuckRejectOutcome.NoLongerWaiting, RefusalKind.None),

            // Whisparr can have done it although no answer arrived.
            { Outcome: WhisparrOutcome.NoAnswer } => NotRejected(RefusalKind.InstanceDidNotReportTheChange),
            _ => NotRejected(Refusal.OfWrite(sent)),
        };
    }

    private static StuckRejectResult NotRejected(RefusalKind refusal) => new(StuckRejectOutcome.NotRejected, refusal);
}
