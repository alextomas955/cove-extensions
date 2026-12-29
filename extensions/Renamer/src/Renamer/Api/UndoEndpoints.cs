using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Renamer.Contracts;
using Renamer.Execution;

namespace Renamer.Api;

internal static class UndoEndpoints
{
    private const string UndoRoute = "/undo";
    private const string LastBatchRoute = "/last-batch";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        routes.MapPost(UndoRoute,
            (ICurrentPrincipalAccessor principal, UndoRun undo, CancellationToken ct)
                => UndoAsync(principal, undo, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyWrite)
            .RequireCovePermission(Permissions.FilesRead)
            .WithName("RenamerUndo")
            .WithSummary("Undo the last rename batch")
            .WithDescription(
                "Moves the files of the most recent batch back to the names they had. Every arm that answers carries counts, including the one where there was nothing left to undo, so a caller never has to infer what happened. A refusal is the exception and answers 403 with none: the caller may hold no write permission at all, or not the permission for a kind the batch touched, or not the right to an entity in it.");

        routes.MapGet(LastBatchRoute,
            (CoveRevertJournal journal, CancellationToken ct) => LastBatchAsync(journal, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerGetLastBatch")
            .WithSummary("Summarize the last rename batch")
            .WithDescription(
                "What an undo would act on, and whether it still can: a batch expires, and one already undone reports as consumed.");
    }

    // The route cannot know which kinds and items the last rename touched, so UndoRun checks those.
    internal static async Task<Results<Ok<UndoResult>, ForbiddenProblem>> UndoAsync(
        ICurrentPrincipalAccessor principal, UndoRun undo, CancellationToken ct)
        => await undo.RunAsync(principal.Current, ct) is { } result
            ? TypedResults.Ok(result)
            : new ForbiddenProblem();

    internal static async Task<Ok<LastBatchSummary>> LastBatchAsync(
        CoveRevertJournal journal, CancellationToken ct)
    {
        // The same read that UndoRun uses, so that the page describes what the button will do.
        var summary = await journal.ReadUndoTargetAsync(ct);
        return TypedResults.Ok(new LastBatchSummary(
            HasBatch: summary is not null,
            Count: summary?.OriginalCount ?? 0,
            RemainingCount: summary?.Remaining ?? 0,
            UnrestorableCount: summary?.UnrestorableCount ?? 0,
            WrittenAtUtcTicks: summary?.OpenedAtUtcTicks ?? 0,
            ExpiresAtUtcTicks: summary is null
                ? 0
                : summary.Value.OpenedAtUtcTicks + CoveRevertJournal.RetentionWindow.Ticks,
            Consumed: summary is not null && summary.Value.Remaining == 0));
    }
}
