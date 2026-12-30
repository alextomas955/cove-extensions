using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Renaming;

namespace WhisparrSync.Setup;

internal static class SetupEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        // The read tier: every page whose controls change Whisparr reads it to say why they are
        // off.
        endpoints.MapGet("/setup", ReadSetupAsync)
            .WithName("WhisparrSyncGetSetupCheck")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        endpoints.MapPost("/setup/check", CheckSetupAsync)
            .WithName("WhisparrSyncRunSetupCheck")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        endpoints.MapPost("/setup/renaming", ActOnRenamingAsync)
            .WithName("WhisparrSyncActOnRenaming")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .DropsSetupReading();

        endpoints.MapPost("/setup/setting", ChangeSetupSettingAsync)
            .WithName("WhisparrSyncChangeSetupSetting")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

        // The read tier, because the controls that ask Whisparr again are on ordinary pages. It
        // replaces only a reading that found Whisparr unreachable or too old, and each such reading once,
        // so repeating it adds at most one check to each lifetime of such a reading.
        endpoints.MapPost("/setup/read-again", ReadSetupAgainAsync)
            .WithName("WhisparrSyncReadSetupAgain")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    private static async Task<Ok<SetupCheckView>> ReadSetupAsync(
        SetupReadingHold hold, ICurrentPrincipalAccessor principal, CancellationToken ct)
        => TypedResults.Ok(
            For(principal.Current, (await hold.ReadAsync(ct).ConfigureAwait(false)).View));

    private static async Task<Ok<SetupCheckView>> CheckSetupAsync(
        WhisparrRenaming renaming,
        SetupReadingHold hold,
        CancellationToken ct)
    {
        // The connection check comes first, so a Whisparr that does not answer is waited for once.
        var view = (await hold.FreshAsync(ct).ConfigureAwait(false)).View;
        var connected = view.Items.Any(item =>
            item is { Kind: SetupCheckKind.Connection, State: SetupCheckState.Passed });
        return TypedResults.Ok(
            connected && await renaming.SettleAsync(ct).ConfigureAwait(false)
                ? (await hold.FreshAsync(ct).ConfigureAwait(false)).View
                : view);
    }

    private static async Task<Ok<RenamingActionResult>> ActOnRenamingAsync(
        RenamingActionRequest request,
        WhisparrRenaming renaming,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        return TypedResults.Ok(await (request.Action switch
        {
            RenamingAction.TurnBackOn => renaming.TurnBackOnAsync(ct),
            RenamingAction.LeaveOff => renaming.LeaveOffAsync(ct),
            RenamingAction.Acknowledge => renaming.AcknowledgeAsync(ct),
            _ => throw new UnreachableException(),
        }).ConfigureAwait(false));
    }

    private static async Task<Ok<SetupSettingResult>> ChangeSetupSettingAsync(
        SetupSettingRequest request,
        WhisparrTargets targets,
        SerialGate<SettingChange> gate,
        SetupReadingHold hold,
        ILogger<SettingChange> log,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var change = SettingChange.Setup(
            request.Setting, enabled: request.Setting is not SetupSetting.RenameFolders);
        return TypedResults.Ok(new SetupSettingResult(
            await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
                ? await change.ApplyAsync(gate, instance, hold, log, ct).ConfigureAwait(false)
                : SettingChangeOutcome.NotAnswered));
    }

    private static async Task<Ok<SetupCheckView>> ReadSetupAgainAsync(
        SetupReadingHold hold, ICurrentPrincipalAccessor principal, CancellationToken ct)
        => TypedResults.Ok(
            For(principal.Current, (await hold.ReadAgainAsync(ct).ConfigureAwait(false)).View));

    // The folders and the version are for the settings page. An account that cannot configure the
    // extension reads only whether each check passed.
    private static SetupCheckView For(CovePrincipal? caller, SetupCheckView view)
        => caller?.Has(Permissions.ExtensionsConfigure) is true
            ? view
            : view with
            {
                Items = [.. view.Items.Select(item => item with { Subject = null })],
                Version = null,
            };
}
