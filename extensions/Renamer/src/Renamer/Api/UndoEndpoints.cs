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

/// <summary>Undoes the last rename, and answers what that would put back.</summary>
internal static class UndoEndpoints
{
    private const string UndoRoute = "/undo";
    private const string LastBatchRoute = "/last-batch";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        // /undo takes no request body: it operates on "the last batch", and binding no body avoids
        // the host's enum-converter 400 trap.
        routes.MapPost(UndoRoute,
            (ICurrentPrincipalAccessor principal, UndoRun undo, CancellationToken ct)
                => UndoAsync(principal, undo, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyWrite)
            .WithName("RenamerUndo")
            .WithSummary("Undo the last rename batch")
            .WithDescription(
                "Moves the files of the most recent batch back to the names they had. Every arm that answers carries counts, including the one where there was nothing left to undo, so a caller never has to infer what happened. A refusal is the exception and answers 403 with none: the caller may hold no write permission at all, or not the permission for a kind the batch touched, or not the right to an entity in it.");

        routes.MapGet(LastBatchRoute,
            (ICurrentPrincipalAccessor principal, CoveRevertJournal journal, CancellationToken ct)
                => LastBatchAsync(principal, journal, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerGetLastBatch")
            .WithSummary("Summarize the last rename batch")
            .WithDescription(
                "What an undo would act on, and whether it still can: a batch expires, and one already undone reports as consumed.");
    }

    // Refuses a caller holding no write permission before any journal read or disk touch, so an
    // unauthorized caller cannot learn whether a batch exists. The run checks the batch's own kinds and
    // entities.
    internal static async Task<Results<Ok<UndoResult>, ForbiddenProblem>> UndoAsync(
        ICurrentPrincipalAccessor principal, UndoRun undo, CancellationToken ct)
        => RoutePermissions.HasAnyWrite(principal) && await undo.RunAsync(principal.Current, ct) is { } result
            ? TypedResults.Ok(result)
            : new ForbiddenProblem();

    // The summary of the rename an undo would act on, totalled over every batch that rename opened,
    // so a whole-library run reports what one press puts back.
    //
    // Spent is derived from the aggregate, not stored: a row exists exactly while its file still
    // needs restoring, so "nothing remains" and "already undone" are one fact and cannot disagree.
    // Reads the batch rows only and never pages the row table, so the response size is fixed
    // whatever the rename's size.
    internal static async Task<Results<Ok<LastBatchSummary>, ForbiddenProblem>> LastBatchAsync(
        ICurrentPrincipalAccessor principal, CoveRevertJournal journal, CancellationToken ct)
    {
        // The summary carries no paths and no kind, so any kind's read permission admits it.
        if (!RoutePermissions.HasAnyRead(principal))
        {
            return new ForbiddenProblem();
        }

        // The same read /undo names its target with, so the line this feeds describes the work the
        // button will do.
        var summary = await journal.ReadUndoTargetAsync(ct);
        return TypedResults.Ok(new LastBatchSummary(
            HasBatch: summary is not null,
            Count: summary?.OriginalCount ?? 0,
            RemainingCount: summary?.Remaining ?? 0,
            UnrestorableCount: summary?.UnrestorableCount ?? 0,
            WrittenAtUtcTicks: summary?.OpenedAtUtcTicks ?? 0,
            // Read from the constant the purge measures against, so the moment the panel prints and the
            // moment the rows go are the same rule rather than two copies of it.
            ExpiresAtUtcTicks: summary is null
                ? 0
                : summary.Value.OpenedAtUtcTicks + CoveRevertJournal.RetentionWindow.Ticks,
            Consumed: summary is not null && summary.Value.Remaining == 0));
    }
}
