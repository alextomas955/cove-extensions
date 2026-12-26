using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Renaming;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>The routes of the setup check.</summary>
internal static class SetupEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        // The read tier: every page whose controls change Whisparr reads it to say why they are off.
        endpoints.MapGet("/setup",
            (ICurrentPrincipalAccessor principal, SetupReadingHold hold,
             CancellationToken ct)
                => ReadSetupAsync(principal, hold, ct))
            .WithName("WhisparrSyncGetSetupCheck")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        endpoints.MapPost("/setup/check",
            (ICurrentPrincipalAccessor principal, WhisparrRenaming renaming, SetupReadingHold hold,
             CancellationToken ct)
                => CheckSetupAsync(principal, renaming, hold, ct))
            .WithName("WhisparrSyncRunSetupCheck")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost("/setup/renaming",
            (RenamingActionRequest request, ICurrentPrincipalAccessor principal,
             WhisparrRenaming renaming, CancellationToken ct)
                => ActOnRenamingAsync(request, principal, renaming, ct))
            .WithName("WhisparrSyncActOnRenaming")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();

        endpoints.MapPost("/setup/setting",
            (SetupSettingRequest request, ICurrentPrincipalAccessor principal,
             WhisparrTargets targets, SerialGate<SettingChange> gate, SetupReadingHold hold,
             ILogger<SettingChange> log, CancellationToken ct)
                => ChangeSetupSettingAsync(request, principal, targets, gate, hold, log, ct))
            .WithName("WhisparrSyncChangeSetupSetting")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();

        // The read tier, because the controls that ask Whisparr again sit on pages a reader opens.
        // It replaces only a reading that found Whisparr unreachable, and each such reading once, so
        // repeating it adds at most one check to each unreachable lifetime.
        endpoints.MapPost("/setup/read-again",
            (ICurrentPrincipalAccessor principal, SetupReadingHold hold,
             CancellationToken ct)
                => ReadSetupAgainAsync(principal, hold, ct))
            .WithName("WhisparrSyncReadSetupAgain")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    private static async Task<Results<Ok<SetupCheckView>, ForbiddenProblem>> ReadSetupAsync(
        ICurrentPrincipalAccessor principal,
        SetupReadingHold hold,
        CancellationToken ct)
        => RoutePermissions.MayRead(principal)
            ? TypedResults.Ok((await hold.ReadAsync(ct).ConfigureAwait(false)).View)
            : new ForbiddenProblem();

    private static async Task<Results<Ok<SetupCheckView>, ForbiddenProblem>> CheckSetupAsync(
        ICurrentPrincipalAccessor principal,
        WhisparrRenaming renaming,
        SetupReadingHold hold,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        // The connection check comes first, so an instance that does not answer is waited for once.
        var view = (await hold.FreshAsync(ct).ConfigureAwait(false)).View;
        var connected = view.Items.Any(item =>
            item is { Kind: SetupCheckKind.Connection, State: SetupCheckState.Passed });
        return TypedResults.Ok(
            connected && await renaming.SettleAsync(ct).ConfigureAwait(false)
                ? (await hold.FreshAsync(ct).ConfigureAwait(false)).View
                : view);
    }

    private static async Task<Results<Ok<RenamingActionResult>, ForbiddenProblem>> ActOnRenamingAsync(
        RenamingActionRequest request,
        ICurrentPrincipalAccessor principal,
        WhisparrRenaming renaming,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        return TypedResults.Ok(await (request.Action switch
        {
            RenamingAction.TurnBackOn => renaming.TurnBackOnAsync(ct),
            RenamingAction.LeaveOff => renaming.LeaveOffAsync(ct),
            RenamingAction.Acknowledge => renaming.AcknowledgeAsync(ct),
            _ => throw new UnreachableException(),
        }).ConfigureAwait(false));
    }

    private static async Task<Results<Ok<SetupSettingResult>, ForbiddenProblem>> ChangeSetupSettingAsync(
        SetupSettingRequest request,
        ICurrentPrincipalAccessor principal,
        WhisparrTargets targets,
        SerialGate<SettingChange> gate,
        SetupReadingHold hold,
        ILogger<SettingChange> log,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        var change = request.Setting is SetupSetting.RenameFolders
            ? SettingChange.MediaManagement(request.Setting, enabled: false)
            : SettingChange.MediaManagement(request.Setting, enabled: true);
        return TypedResults.Ok(new SetupSettingResult(
            await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
                ? await change.ApplyAsync(gate, instance, hold, log, ct).ConfigureAwait(false)
                : SettingChangeOutcome.NotAnswered));
    }

    private static async Task<Results<Ok<SetupCheckView>, ForbiddenProblem>> ReadSetupAgainAsync(
        ICurrentPrincipalAccessor principal,
        SetupReadingHold hold,
        CancellationToken ct)
        => RoutePermissions.MayRead(principal)
            ? TypedResults.Ok((await hold.ReadAgainAsync(ct).ConfigureAwait(false)).View)
            : new ForbiddenProblem();
}
