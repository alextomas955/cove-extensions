using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMissingTrackEndpoints(IEndpointRouteBuilder endpoints)
    {
        // The offer is its own route rather than a member of the catalogue page: the refused paths
        // that build that page resolve no instance, and this has to answer on every one of them.
        endpoints.MapGet(MissingEntryOfferRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal,
             WhisparrAccess whisparr, CancellationToken ct)
                => ReadMissingEntryOfferAsync(route, principal, whisparr, ct))
            .WithName("WhisparrSyncGetMissingEntryOffer")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        endpoints.MapPost(MissingTrackRoute,
            ([AsParameters] EntityRoute route, MissingEntryRequest? request,
             ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, MissingEntryAccess entry,
             CancellationToken ct)
                => AddEntityAsync(route, request, principal, whisparr, entry, ct))
            .WithName("WhisparrSyncTrackMissingEntry")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Answered from the stored connection alone. Nothing outbound is sent, so the choice opens at the
    // same speed whatever the instance is doing.
    internal static async Task<Results<Ok<MissingEntryOffer>, BadRequest, ForbiddenProblem>>
        ReadMissingEntryOfferAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            CancellationToken ct)
    {
        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        return TypedResults.Ok(
            await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false) is null
                ? MissingEntryOffer.NotConfigured
                : new MissingEntryOffer(EntryModesOn(entityKind)));
    }

    // The offer and the act both read MonitorsKind, so the control cannot go on offering a mode the
    // route refuses. The narrower scope is a studio fact: the field it is expressed through exists
    // on the studio resource alone, so every other kind is offered the one monitor mode.
    private static List<MissingEntryMode> EntryModesOn(WhisparrEntityKind kind)
    {
        if (!MonitorsKind(kind))
        {
            return [];
        }

        return ExpressesAScope(kind)
            ? [MissingEntryMode.TrackOnly, MissingEntryMode.MonitorNewReleases, MissingEntryMode.MonitorAllScenes]
            : [MissingEntryMode.TrackOnly, MissingEntryMode.MonitorAllScenes];
    }

    // What a reader is missing is composed from the instance's own list, and an instance lists
    // nothing for an entity it has never been told about. The mode decides what the entity arrives
    // wanting.
    internal async Task<Results<Ok<MissingTrackResult>, BadRequest, ForbiddenProblem>>
        AddEntityAsync(
            EntityRoute route,
            MissingEntryRequest? request,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            MissingEntryAccess entry,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        var log = whisparr.Log;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind) || !MonitorsKind(entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(
                new MissingTrackResult(MissingTrackOutcome.NotStarted));
        }

        // No source read means no identifier can be chosen, so nothing was sent.
        if (target.Source is not { } source)
        {
            return TypedResults.Ok(new MissingTrackResult(MissingTrackOutcome.NotStarted));
        }

        var mode = request?.Mode ?? MissingEntryMode.TrackOnly;

        return TypedResults.Ok(
            mode is MissingEntryMode.TrackOnly
                ? await TrackEntityAsync(entityKind, coveId, target, source, entry, log, ct)
                    .ConfigureAwait(false)
                : await MonitorEntityForItsCatalogueAsync(
                    entityKind, coveId, ScopeOf(mode), target, entry, log, ct)
                    .ConfigureAwait(false));
    }

    // The same operation the entity monitor button is carried out by, followed by the same
    // reflect-owned run, so the two cannot come to behave differently for one gesture.
    private async Task<MissingTrackResult> MonitorEntityForItsCatalogueAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitorScope scope,
        MonitoringTarget target,
        MissingEntryAccess entry,
        ILogger log,
        CancellationToken ct)
    {
        var (identities, cache, work, _) = entry;
        var (_, scopes, _) = work;

        var (monitoring, listedScenesUnmarked, _) = await MonitorResolvedAsync(
            new MonitoredEntity(kind, coveId),
            target,
            identities,
            log,
            scope,
            EntityRootThrough(scopes, target, FilesOfEntity(kind, coveId)),
            ct).ConfigureAwait(false);

        if (monitoring.Refusal is not MonitorRefusalKind.None)
        {
            if (monitoring.Refusal is MonitorRefusalKind.InstanceDidNotReportTheChange)
            {
                cache.Forget();
            }

            return new MissingTrackResult(
                OutcomeOf(monitoring.Refusal), monitoring.GoneChoice, monitoring.LibraryPath);
        }

        if (monitoring.Monitored)
        {
            await EnqueueReflectOwnedAsync(work, kind, coveId, listedScenesUnmarked, ct)
                .ConfigureAwait(false);
        }

        cache.Forget();
        return new MissingTrackResult(MissingTrackOutcome.Added);
    }

    private static MonitorScope ScopeOf(MissingEntryMode mode)
        => mode switch
        {
            MissingEntryMode.MonitorNewReleases => MonitorScope.FutureScenes,
            MissingEntryMode.MonitorAllScenes => MonitorScope.AllScenes,
            _ => throw new ArgumentOutOfRangeException(
                nameof(mode), mode, "This mode names no monitor scope."),
        };

    // The monitoring vocabulary read into this surface's own. Several identities collapse into the
    // one kind that names no usable identifier, which is what the catalogue add already answers for
    // an identity it could not resolve.
    private static MissingTrackOutcome OutcomeOf(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.None => MissingTrackOutcome.Added,
            MonitorRefusalKind.NoIdentityInThisNamespace
                or MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                => MissingTrackOutcome.NoIdentifier,
            MonitorRefusalKind.NoQualityProfile or MonitorRefusalKind.NoRootFolder
                => MissingTrackOutcome.NoAddDefaults,
            MonitorRefusalKind.NoAgreedRootForThisEntity
                => MissingTrackOutcome.NoAgreedRootForThisEntity,
            MonitorRefusalKind.NoRootFolderInThisLibraryPath
                => MissingTrackOutcome.NoRootFolderInThisLibraryPath,
            MonitorRefusalKind.ChosenQualityProfileGone => MissingTrackOutcome.ChosenQualityProfileGone,
            MonitorRefusalKind.ChosenRootFolderGone => MissingTrackOutcome.ChosenRootFolderGone,
            MonitorRefusalKind.InstanceRefused => MissingTrackOutcome.Refused,
            MonitorRefusalKind.NotConfigured
                or MonitorRefusalKind.DidNotReachWhisparr
                or MonitorRefusalKind.AnswerTooLargeToRead
                or MonitorRefusalKind.MetadataSourceNotRead
                or MonitorRefusalKind.InstanceHoldsNoSuchEntity
                => MissingTrackOutcome.NotStarted,
            MonitorRefusalKind.InstanceDidNotReportTheChange => MissingTrackOutcome.NotConfirmed,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal has no outcome written down for it."),
        };

    // Adds the entity so the instance tracks its catalogue, wanting none of it. It is registered at
    // the root that holds most of its files, as every other add is. An entity the instance already
    // holds is turned into a tracked one where it stands. Either way the files the library already
    // holds are then linked, so the instance does not list the scenes the person owns as missing.
    private async Task<MissingTrackResult>
        TrackEntityAsync(
            WhisparrEntityKind entityKind,
            int coveId,
            MonitoringTarget target,
            MetadataSource source,
            MissingEntryAccess entry,
            ILogger log,
            CancellationToken ct)
    {
        var (identities, cache, work, _) = entry;
        var (_, scopes, _) = work;

        var identity = await identities
            .ResolveAsync(entityKind, coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.ForeignId is not { Length: > 0 } foreignId)
        {
            return new MissingTrackResult(MissingTrackOutcome.NoIdentifier);
        }

        var acting = HeldActingFor(entityKind, target)(foreignId);
        var held = await ContainedAsync(() => acting.ReadEntity(ct), target, log, ct)
            .ConfigureAwait(false);
        if (held is null)
        {
            return new MissingTrackResult(MissingTrackOutcome.NotStarted);
        }

        var answer = MonitoringProjector.Classify(held);
        switch (answer.Reading)
        {
            case MonitoringProjector.EntityReading.Held:
                var outcome = await TrackHeldEntityAsync(
                        entityKind, held.Body, target, acting, log, ct)
                    .ConfigureAwait(false);
                cache.Forget();
                if (outcome is MissingTrackOutcome.Added)
                {
                    await EnqueueReflectOwnedAsync(work, entityKind, coveId, markListed: false, ct)
                        .ConfigureAwait(false);
                }

                return new MissingTrackResult(outcome);
            case MonitoringProjector.EntityReading.NotHeld:
                break;
            default:
                return new MissingTrackResult(OutcomeOf(RefusalIn(answer)));
        }

        var read = await ReadAddDefaultsAsync(
                target, log, EntityRootThrough(scopes, target, FilesOfEntity(entityKind, coveId)), ct)
            .ConfigureAwait(false);
        if (read.Defaults is not { } defaults)
        {
            return new MissingTrackResult(
                OutcomeOf(read.Refusal.Kind), read.Refusal.GoneChoice, read.Refusal.LibraryPath);
        }

        WhisparrResponse answered;
        try
        {
            answered = entityKind == WhisparrEntityKind.Studio
                ? await target.Instance.TrackStudioCatalogueAsync(foreignId, defaults, ct)
                    .ConfigureAwait(false)
                : await target.Instance.TrackPerformerCatalogueAsync(foreignId, defaults, ct)
                    .ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.TrackRequestContained(
                log,
                WhisparrSyncLog.Classify(failure),
                target.Binding.BaseAddress.Host);
            return new MissingTrackResult(MissingTrackOutcome.NotStarted);
        }

        if (answered.StatusCode is < 200 or > 299)
        {
            return new MissingTrackResult(MissingTrackOutcome.Refused);
        }

        await RequestCatalogueReadAfterAddAsync(entityKind, answered.Body, target, log, ct)
            .ConfigureAwait(false);

        // What was held predates the entity, so the next read reaches the instance rather than
        // answering that it still holds nothing.
        cache.Forget();
        await EnqueueReflectOwnedAsync(work, entityKind, coveId, markListed: false, ct)
            .ConfigureAwait(false);
        return new MissingTrackResult(MissingTrackOutcome.Added);
    }

    // The instance reads a held entity's catalogue unprompted only on its daily refresh, so it is
    // asked to read it now.
    private static async Task<MissingTrackOutcome> TrackHeldEntityAsync(
        WhisparrEntityKind kind,
        string body,
        MonitoringTarget target,
        HeldActing acting,
        ILogger log,
        CancellationToken ct)
    {
        if (MonitoringProjector.ReadsCatalogueIn(body) == true)
        {
            return MissingTrackOutcome.Added;
        }

        if (MonitoringProjector.EntityIdIn(body) is not { } entityId)
        {
            return MissingTrackOutcome.Refused;
        }

        var answered = await ContainedAsync(() => acting.Track(entityId, ct), target, log, ct)
            .ConfigureAwait(false);
        var tracked = answered?.Outcome() switch
        {
            null => MissingTrackOutcome.NotStarted,
            MonitorRefusalKind.None => MissingTrackOutcome.Added,
            _ => MissingTrackOutcome.Refused,
        };
        if (tracked is MissingTrackOutcome.Added)
        {
            // Its answer is not read: the instance's daily refresh reads the catalogue anyway.
            await ContainedAsync(
                () => target.Instance.RefreshCatalogueAsync(kind, entityId, ct), target, log, ct)
                .ConfigureAwait(false);
        }

        return tracked;
    }
}
