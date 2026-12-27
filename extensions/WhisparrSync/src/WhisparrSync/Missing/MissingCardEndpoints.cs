using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>The one catalogue scene a route names, under the entity whose tab listed it.</summary>
/// <remarks>Every member binds by name from the route. The identifier is the provider's, not the
/// instance's.</remarks>
internal sealed record MissingSceneRoute(string Kind, int CoveId, string ProviderSceneId);

/// <summary>The routes of one card of the Missing tab.</summary>
internal sealed class MissingCardEndpoints(
    IAuthorizationService authz,
    WhisparrTargets targets,
    IExtensionServiceScopeFactory scopes,
    InstanceCatalogueCache cache)
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/monitor",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(scene, principal, cards.MonitorAsync, ct))
            .WithName("WhisparrSyncMonitorMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/unmonitor",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(scene, principal, cards.UnmonitorAsync, ct))
            .WithName("WhisparrSyncUnmonitorMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/search",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(scene, principal, cards.SearchAsync, ct))
            .WithName("WhisparrSyncSearchMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    private async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>> ActAsync(
        MissingSceneRoute scene,
        ICurrentPrincipalAccessor principal,
        Func<SceneVerbTarget, MonitoredEntity, CancellationToken, Task<MissingSceneActionResult>> act,
        CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = scene;
        if (!RouteInput.TryReadEntity(new EntityRoute(kind, coveId), out var owning)
            || !RouteInput.IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.CallerMayReadAsync(authz, principal, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        return TypedResults.Ok(await targets.ResolveAsync(ct).ConfigureAwait(false) is { } target
            ? await act(
                new SceneVerbTarget(target, providerSceneId), new MonitoredEntity(owning, coveId), ct)
                .ConfigureAwait(false)
            : CardRefused(SceneRefusalKind.DidNotReachWhisparr));
    }

    // Marks one catalogue scene as wanted without acquiring it: the scene add, with the
    // acquisition-suppressing flag from the constant every non-grabbing body reads.
    private async Task<MissingSceneActionResult> MonitorAsync(
        SceneVerbTarget scene, MonitoredEntity owning, CancellationToken ct)
    {
        if (scene.Target.Source is null)
        {
            return CardRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        if (await scene.ExclusionRefusalAsync(selection: null, ct).ConfigureAwait(false)
            is var excluded and not SceneRefusalKind.None)
        {
            return CardRefused(excluded);
        }

        // The instance lists this tab's catalogue from its own rows, so a scene a reader can press
        // is normally one the instance already holds a row for, and marking it is a flip of that
        // row. Composing an add for it would ask the instance to create what it has, which it turns
        // down.
        if (await MarkHeldRowAsync(scene, monitored: true, ct).ConfigureAwait(false) is { } marked)
        {
            return marked;
        }

        var defaults = await AddDefaultsResolver
            .ForEntityInRequestAsync(scopes, scene.Target, owning, ct)
            .ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return CardRefused(SceneAnswers.RefusalFor(defaults.Refusal.Kind)) with
            {
                GoneQualityProfile = defaults.Refusal.GoneQualityProfile,
                LibraryPath = defaults.Refusal.LibraryPath,
            };
        }

        var added = await new SceneRegistrar(scene.Target)
            .AddAsync(scene.RemoteId, monitored: true, composeWith, folder: null, ct).ConfigureAwait(false);

        // An add can give the instance a row the held copy does not list, and one whose answer did
        // not arrive may still have landed, so the next read reaches the instance.
        cache.Forget();

        return MarkedAs(WhisparrEntityState.Monitored, added);
    }

    // Stops the instance wanting one catalogue scene. Only a row the instance holds can be
    // unmonitored, so a scene it holds no row for is answered as not added and nothing is sent.
    private async Task<MissingSceneActionResult> UnmonitorAsync(
        SceneVerbTarget scene, MonitoredEntity _, CancellationToken ct)
    {
        if (scene.Target.Source is null)
        {
            return CardRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        return await MarkHeldRowAsync(scene, monitored: false, ct).ConfigureAwait(false)
            ?? new MissingSceneActionResult(
                WhisparrEntityState.NotAdded, SceneRefusalKind.None, SearchIsWithWhisparr: false);
    }

    // The mark writes, so the row is read from the instance as it stands now and not from the copy the
    // tab was drawn from. That copy can predate a row the instance gained since, and an add for that
    // scene is turned down.
    //
    // Null answers one thing only: the instance names no row with a usable id for this scene. A read
    // that did not arrive is a result, so a caller cannot read a failure as an absent row.
    private async Task<MissingSceneActionResult?> MarkHeldRowAsync(
        SceneVerbTarget scene, bool monitored, CancellationToken ct)
    {
        if (await scene.ReadRowAsync(ct).ConfigureAwait(false) is not { } row)
        {
            return CardRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        if (row.InstanceId is not { } sceneId)
        {
            return null;
        }

        var marked = scene.Target.Counted(
            await scene.Target.Instance.SetSceneMonitoredAsync(sceneId, monitored, ct).ConfigureAwait(false));

        // The flip is a write, and one whose answer did not arrive may still have landed, so what the
        // instance now holds is its own to state on the next read.
        cache.Forget();

        return MarkedAs(
            monitored ? WhisparrEntityState.Monitored : WhisparrEntityState.Unmonitored, marked);
    }

    private static MissingSceneActionResult MarkedAs(
        WhisparrEntityState asked, WhisparrAnswer answered)
        => answered.Taken
            ? new MissingSceneActionResult(asked, SceneRefusalKind.None, SearchIsWithWhisparr: false)
            : CardRefused(SceneAnswers.RefusalFor(Refusal.OfWrite(answered)));

    // The one verb on this surface that can make an instance download. The command names the
    // instance's own scene identifier and the browser holds only the provider's, so the scene is
    // read first.
    private async Task<MissingSceneActionResult> SearchAsync(
        SceneVerbTarget scene, MonitoredEntity _, CancellationToken ct)
    {
        if (await scene.ReadRowAsync(ct).ConfigureAwait(false) is not { } row)
        {
            return CardRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        if (row.State != WhisparrEntityState.NotAdded
            && await scene.ExclusionRefusalAsync(selection: null, ct).ConfigureAwait(false)
                is var excluded and not SceneRefusalKind.None)
        {
            return CardRefused(excluded);
        }

        var outcome = await SceneSearch.SearchRowAsync(row, scene.Target, ct).ConfigureAwait(false);
        if (outcome == SceneSearchOutcome.NoEntry)
        {
            // The held copy names a scene Whisparr no longer holds, so the next read reaches the
            // instance.
            cache.Forget();
        }

        // The state read off the scene's own row. A search changes what the instance is looking for
        // and not what it holds.
        return outcome switch
        {
            SceneSearchOutcome.Confirmed or SceneSearchOutcome.Unconfirmed
                => new MissingSceneActionResult(
                    row.State,
                    SceneRefusalKind.None,
                    SearchIsWithWhisparr: outcome is SceneSearchOutcome.Confirmed),
            SceneSearchOutcome.NoEntry
                => new MissingSceneActionResult(
                    WhisparrEntityState.NotAdded,
                    SceneRefusalKind.WhisparrHasNoEntryForScene,
                    SearchIsWithWhisparr: false),
            SceneSearchOutcome.DidNotReach => CardRefused(SceneRefusalKind.DidNotReachWhisparr),
            SceneSearchOutcome.Declined => CardRefused(SceneRefusalKind.InstanceRefused),
            _ => throw new UnreachableException(),
        };
    }

    private static MissingSceneActionResult CardRefused(SceneRefusalKind refusal)
        => new(WhisparrEntityState.StatusUnknown, refusal, SearchIsWithWhisparr: false);
}
