using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSetupEndpoints(IEndpointRouteBuilder endpoints)
    {
        // The read tier: every page whose controls change Whisparr reads it to say why they are off.
        endpoints.MapGet(SetupRoute,
            (ICurrentPrincipalAccessor principal, SetupReadingHold hold,
             IExtensionServiceScopeFactory scopes, CancellationToken ct)
                => ReadSetupAsync(principal, hold, scopes, ct))
            .WithName("WhisparrSyncGetSetupCheck")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        endpoints.MapPost(SetupCheckRoute,
            (ICurrentPrincipalAccessor principal, WhisparrRenaming renaming, SetupReadingHold hold,
             IExtensionServiceScopeFactory scopes, CancellationToken ct)
                => CheckSetupAsync(principal, renaming, hold, scopes, ct))
            .WithName("WhisparrSyncRunSetupCheck")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPost(SetupRenamingRoute,
            (RenamingActionRequest request, ICurrentPrincipalAccessor principal,
             WhisparrRenaming renaming, CancellationToken ct)
                => ActOnRenamingAsync(request, principal, renaming, ct))
            .WithName("WhisparrSyncActOnRenaming")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .DropsSetupReading();

        endpoints.MapPost(SetupSettingRoute,
            (SetupSettingRequest request, ICurrentPrincipalAccessor principal,
             WhisparrTargets targets, SerialGate<SettingChange> gate, SetupReadingHold hold, CancellationToken ct)
                => ChangeSetupSettingAsync(request, principal, targets, gate, hold, ct))
            .WithName("WhisparrSyncChangeSetupSetting")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .DropsSetupReading();

        // The read tier, because the controls that ask Whisparr again sit on pages a reader opens.
        // It replaces only a reading that found Whisparr unreachable, and each such reading once, so
        // repeating it adds at most one check to each unreachable lifetime.
        endpoints.MapPost(SetupReadAgainRoute,
            (ICurrentPrincipalAccessor principal, SetupReadingHold hold,
             IExtensionServiceScopeFactory scopes, CancellationToken ct)
                => ReadSetupAgainAsync(principal, hold, scopes, ct))
            .WithName("WhisparrSyncReadSetupAgain")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);
    }

    private static async Task<Results<Ok<SetupCheckView>, ForbiddenProblem>> ReadSetupAsync(
        ICurrentPrincipalAccessor principal,
        SetupReadingHold hold,
        IExtensionServiceScopeFactory scopes,
        CancellationToken ct)
        => HasReadPermission(principal)
            ? TypedResults.Ok((await hold.ReadAsync(scopes, ct).ConfigureAwait(false)).View)
            : new ForbiddenProblem();

    private static async Task<Results<Ok<SetupCheckView>, ForbiddenProblem>> CheckSetupAsync(
        ICurrentPrincipalAccessor principal,
        WhisparrRenaming renaming,
        SetupReadingHold hold,
        IExtensionServiceScopeFactory scopes,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        // The connection check comes first, so an instance that does not answer is waited for once.
        var view = (await hold.FreshAsync(scopes, ct).ConfigureAwait(false)).View;
        var connected = view.Items.Any(item =>
            item is { Kind: SetupCheckKind.Connection, State: SetupCheckState.Passed });
        return TypedResults.Ok(
            connected && await renaming.SettleAsync(ct).ConfigureAwait(false)
                ? (await hold.FreshAsync(scopes, ct).ConfigureAwait(false)).View
                : view);
    }

    private static async Task<Results<Ok<RenamingActionResult>, ForbiddenProblem>> ActOnRenamingAsync(
        RenamingActionRequest request,
        ICurrentPrincipalAccessor principal,
        WhisparrRenaming renaming,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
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

    private async Task<Results<Ok<SetupSettingResult>, ForbiddenProblem>> ChangeSetupSettingAsync(
        SetupSettingRequest request,
        ICurrentPrincipalAccessor principal,
        WhisparrTargets targets,
        SerialGate<SettingChange> gate,
        SetupReadingHold hold,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        var change = request.Setting is SetupSetting.RenameFolders
            ? SettingChange.MediaManagement(request.Setting, enabled: false)
            : SettingChange.MediaManagement(request.Setting, enabled: true);
        return TypedResults.Ok(new SetupSettingResult(
            await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
                ? await change.ApplyAsync(gate, instance, hold, _log, ct).ConfigureAwait(false)
                : SettingChangeOutcome.NotAnswered));
    }

    private static async Task<Results<Ok<SetupCheckView>, ForbiddenProblem>> ReadSetupAgainAsync(
        ICurrentPrincipalAccessor principal,
        SetupReadingHold hold,
        IExtensionServiceScopeFactory scopes,
        CancellationToken ct)
        => HasReadPermission(principal)
            ? TypedResults.Ok((await hold.ReadAgainAsync(scopes, ct).ConfigureAwait(false)).View)
            : new ForbiddenProblem();

    // A fresh reading rather than the held one. A linking run starts minutes after the request
    // that queued it, and with the hard-link setting turned off in between every attached file is
    // copied in full and the run reports success. The address is the one the reading describes, which
    // the run passes on so that it acts on no other instance.
    private static async Task<(string? Refused, string? CheckedAddress)> RecheckSetupAsync(
        IExtensionServiceScopeFactory scopes, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var reading = await scope.ServiceProvider.GetRequiredService<SetupReadingHold>()
            .FreshAsync(scopes, ct)
            .ConfigureAwait(false);

        return (
            reading.View.Ready ? null : SetupGate.RunSentence(reading.View),
            reading.Address);
    }
}
