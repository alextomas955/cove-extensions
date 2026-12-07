using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMissingCardEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(MissingSceneMonitorRoute,
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             WhisparrAccess whisparr, IEntityIdentityPort identities,
             [FromServices] InstanceCatalogueCache cache, IServiceScopeFactory scopes, CancellationToken ct)
                => MonitorMissingSceneAsync(
                    scene, principal, whisparr, identities, cache, scopes, ct))
            .WithName("WhisparrSyncMonitorMissingScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPost(MissingSceneSearchRoute,
            ([AsParameters] MissingSceneRoute addressed, ICurrentPrincipalAccessor principal,
             WhisparrAccess whisparr, CancellationToken ct)
                => SearchMissingSceneAsync(addressed, principal, whisparr, ct))
            .WithName("WhisparrSyncSearchMissingScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // The identifier is the one value on this surface a caller names, so it is bounded before it
    // reaches a request. Both providers issue identifiers far inside this bound: a UUID and a
    // decimal integer.
    private const int ProviderSceneIdBound = 128;

    // Marks one catalogue scene as wanted without acquiring it: the scene add, with the
    // acquisition-suppressing flag from the constant every non-grabbing body reads.
    internal static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        MonitorMissingSceneAsync(
            MissingSceneRoute scene,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            InstanceCatalogueCache cache,
            IServiceScopeFactory scopes,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var (kind, coveId, providerSceneId) = scene;
        var route = new EntityRoute(kind, coveId);

        var (_, _, _, log) = whisparr;

        // Re-checked here because the route declaration enforces nothing on a minimal API.
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(identities);
        ArgumentNullException.ThrowIfNull(cache);

        if (!TryReadEntity(route, out var owning) || !IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { Source: { } source } target)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        // The instance lists this tab's catalogue from its own rows, so a scene a reader can press
        // is normally one the instance already holds a row for, and marking it is a flip of that
        // row. Composing an add for it would ask the instance to create what it has, which it turns
        // down.
        if (await MarkHeldSceneRowAsync(
                new OwnedSceneAddress(owning, coveId, providerSceneId),
                target, source, identities, cache, log, ct).ConfigureAwait(false) is { } marked)
        {
            return TypedResults.Ok(marked);
        }

        // The catalogue named no row for this scene, which is what the add registers.
        var profiles = await ContainedAsync(
            () => target.Instance.ReadQualityProfilesAsync(ct),
            target,
            log,
            ct).ConfigureAwait(false);
        var roots = profiles is null
            ? null
            : await ContainedAsync(
                () => target.Instance.ReadRootFoldersAsync(ct),
                target,
                log,
                ct).ConfigureAwait(false);
        if (profiles is null || roots is null)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        var defaults = AddDefaultsProjector.From(profiles.Body, roots.Body);
        if (defaults.Defaults is not { } runWide)
        {
            return TypedResults.Ok(NothingWasSent(ActionRefusalFor(defaults.Refusal)));
        }

        var composed = await EntityRootThrough(scopes, target, FilesOfEntity(owning, coveId))(
            runWide, ct).ConfigureAwait(false);
        if (composed.Defaults is not { } composeWith)
        {
            return TypedResults.Ok(NothingWasSent(ActionRefusalFor(composed.Refusal)));
        }

        var added = await ContainedAsync(
            () => target.Instance.AddSceneAsync(
                providerSceneId, composeWith, ct),
            target,
            log,
            ct).ConfigureAwait(false);

        if (added is null)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        return TypedResults.Ok(
            MonitoringProjector.Accepted(added) is MonitorRefusalKind.None
                ? new MissingSceneActionResult(
                    MissingSceneState.Monitored, MissingSceneActionRefusal.None)
                : NothingWasSent(MissingSceneActionRefusal.InstanceRefused));
    }

    // Marks the row the instance already holds for this scene. The row's id is read from the
    // catalogue this tab was drawn from, held for a short window, so the mark normally costs one
    // request.
    //
    // Null answers one thing only: the catalogue arrived and named no row with a usable instance id
    // for this scene. Every other answer, a read that did not arrive included, is a result, so a
    // caller cannot read a failure as an absent row.
    private static async Task<MissingSceneActionResult?>
        MarkHeldSceneRowAsync(
            OwnedSceneAddress scene,
            MonitoringTarget target,
            MetadataSource source,
            IEntityIdentityPort identities,
            InstanceCatalogueCache cache,
            ILogger log,
            CancellationToken ct)
    {
        var (owning, coveId, providerSceneId) = scene;

        // An entity carrying no identifier in the instance's source has no catalogue to hold a row
        // in, so the add is what registers the scene.
        var identity = await identities.ResolveAsync(owning, coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.ForeignId is not { Length: > 0 } foreignId)
        {
            return null;
        }

        var answered = await HeldCatalogueAsync(
            owning, foreignId, target, source, cache, log, ct).ConfigureAwait(false);
        if (answered.Scenes is not { } scenes)
        {
            // An instance holding no entry for the entity holds no row for a scene under it, which
            // is the caller's to answer rather than this one's.
            return answered.Refusal == WhisparrCatalogueRefusal.EntityNotHeld
                ? null
                : NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr);
        }

        var row = scenes.FirstOrDefault(
            scene => string.Equals(
                scene.ProviderSceneId, providerSceneId, StringComparison.Ordinal));
        if (row is not { InstanceSceneId: > 0 })
        {
            return null;
        }

        var marked = await ContainedAsync(
            () => target.Instance.SetSceneMonitoredAsync(
                row.InstanceSceneId,
                monitored: true,
                ct),
            target,
            log,
            ct).ConfigureAwait(false);

        if (marked is null)
        {
            return NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr);
        }

        // The flip is a write, so what the instance now holds is its own to state on the next read.
        cache.Forget();

        return MonitoringProjector.Accepted(marked) is MonitorRefusalKind.None
            ? new MissingSceneActionResult(
                MissingSceneState.Monitored, MissingSceneActionRefusal.None)
            : NothingWasSent(MissingSceneActionRefusal.InstanceRefused);
    }

    // The instance's own list for one entity, held briefly so a page turn and a mark share one read.
    // The read raises where no whole answer arrived rather than answering a refusal, so the failure
    // is contained here and reported as not read.
    private static async Task<WhisparrEntityCatalogue> HeldCatalogueAsync(
        WhisparrEntityKind owning,
        string foreignId,
        MonitoringTarget target,
        MetadataSource source,
        InstanceCatalogueCache cache,
        ILogger log,
        CancellationToken ct)
    {
        if (cache.Held(target.Binding, source, owning, foreignId) is { } held)
        {
            return WhisparrEntityCatalogue.Listing(held);
        }

        WhisparrEntityCatalogue answered;
        try
        {
            answered = await target.Instance.ReadEntityCatalogueAsync(owning, foreignId, ct)
                .ConfigureAwait(false);
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException
            || (failure is TaskCanceledException && !ct.IsCancellationRequested))
        {
            WhisparrSyncLog.SceneStatusReadContained(log, WhisparrSyncLog.Classify(failure));
            return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.NotReached);
        }

        if (answered.Scenes is { } listed)
        {
            cache.Hold(target.Binding, source, owning, foreignId, listed);
        }

        return answered;
    }

    // The one verb on this surface that can make an instance download. The command names the
    // instance's own scene identifier and the browser holds only the provider's, so the scene is
    // read first. The command is then read back by its id, so a success status alone is never the
    // evidence. One read and no loop: nothing here says a release was taken.
    internal static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        SearchMissingSceneAsync(
            MissingSceneRoute addressed,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(addressed);
        var (kind, coveId, providerSceneId) = addressed;
        var route = new EntityRoute(kind, coveId);
        var (_, _, _, log) = whisparr;

        // Re-checked here because the route declaration enforces nothing on a minimal API.
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out _) || !IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        var answered = await ContainedAsync(
            () => target.Instance.ReadSceneByRemoteIdAsync(
                providerSceneId, ct),
            target,
            log,
            ct).ConfigureAwait(false);
        if (answered is null)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        var scene = SceneStatusPort.ReadRow(answered);
        if (scene.State == MissingSceneState.NotAdded)
        {
            return TypedResults.Ok(
                new MissingSceneActionResult(
                    MissingSceneState.NotAdded, MissingSceneActionRefusal.WhisparrHasNoEntryForScene));
        }

        if (scene.State == MissingSceneState.StatusUnknown)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        if (scene.InstanceId is not { } sceneId)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.InstanceRefused));
        }

        var searched = await ContainedAsync(
            () => target.Instance.SearchSceneAsync(sceneId, ct),
            target,
            log,
            ct).ConfigureAwait(false);
        if (searched is null)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        // A body naming no command that can be read is the instance declining, not an accepted
        // search: nothing was named that could be asked about afterwards.
        if (MonitoringProjector.Accepted(searched) is not MonitorRefusalKind.None
            || CommandProjector.IdIn(searched) is not { } commandId)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.InstanceRefused));
        }

        var readBack = await ContainedAsync(
            () => target.Instance.ReadCommandAsync(commandId, ct),
            target,
            log,
            ct).ConfigureAwait(false);
        if (readBack is null)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        // The state read off the scene's own row. A search changes what the instance is looking for
        // and not what it holds.
        return TypedResults.Ok(
            CommandProjector.Confirmed(readBack, commandId)
                ? new MissingSceneActionResult(scene.State, MissingSceneActionRefusal.None)
                : NothingWasSent(MissingSceneActionRefusal.InstanceRefused));
    }

    private static MissingSceneActionResult NothingWasSent(MissingSceneActionRefusal refusal)
        => new(MissingSceneState.StatusUnknown, refusal);

    private static MissingSceneActionRefusal ActionRefusalFor(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.NoQualityProfile
                => MissingSceneActionRefusal.InstanceOffersNoQualityProfile,
            MonitorRefusalKind.NoRootFolder
                => MissingSceneActionRefusal.InstanceOffersNoRootFolder,
            MonitorRefusalKind.NoAgreedRootForThisEntity
                => MissingSceneActionRefusal.NoAgreedRootForThisEntity,
            _ => MissingSceneActionRefusal.InstanceRefused,
        };

    // A control character would reach a JSON body and a header-shaped answer's parser, and neither
    // provider issues one, so the bound is on the shape rather than on either provider's spelling.
    private static bool IsBoundedSceneId(string providerSceneId)
        => !string.IsNullOrWhiteSpace(providerSceneId)
            && providerSceneId.Length <= ProviderSceneIdBound
            && !providerSceneId.Any(char.IsControl)
            && providerSceneId.Trim().Length == providerSceneId.Length;
}

// The scene a mark addresses: the entity whose catalogue listed it, and the provider's identifier
// for the scene itself.
internal sealed record OwnedSceneAddress(
    WhisparrEntityKind Owning, int CoveId, string ProviderSceneId);
