using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Missing;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private const string MissingCountRoute = "/entity/{kind}/{coveId}/missing/count";

    private void MapMissingEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/entity/{kind}/{coveId}/missing",
            ([AsParameters] EntityRoute route, [AsParameters] MissingNarrowing narrowing,
             ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             ProviderEndpointPort endpoints, MissingPagePlanner planner, CancellationToken ct)
                => ReadMissingPageAsync(
                    route, narrowing, principal, targets, endpoints, planner, ct))
            .WithName("WhisparrSyncGetMissingPage")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        endpoints.MapGet(MissingCountRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal,
             WhisparrTargets targets, ProviderEndpointPort endpoints, MissingPagePlanner planner,
             CancellationToken ct)
                => ReadMissingCountAsync(route, principal, targets, endpoints, planner, ct))
            .WithName("WhisparrSyncGetMissingCount")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    // The sort, the title search and every facet selection travel to the provider unchanged, so
    // they narrow the catalogue rather than the page that happened to load.
    private async Task<Results<Ok<MissingPageView>, BadRequest, ForbiddenProblem>>
        ReadMissingPageAsync(
            EntityRoute route,
            MissingNarrowing narrowing,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            ProviderEndpointPort endpoints,
            MissingPagePlanner planner,
            CancellationToken ct)
    {
        var (_, coveId) = route;
        var (page, perPage, sort, q, filters, menusHeld, fresh) = narrowing;

        if (!RoutePermissions.MayRead(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var entityKind)
            || !TryReadPaging(page, perPage, out var readPage, out var readPerPage))
        {
            return TypedResults.BadRequest();
        }

        var (context, refusal) = MissingContextOf(
            await targets.ResolveAsync(ct).ConfigureAwait(false), endpoints);
        if (context is null)
        {
            return TypedResults.Ok(RefusedPage(refusal, providerName: null));
        }

        var request = new MissingPageRequest(
            entityKind,
            coveId,
            readPage,
            readPerPage,
            RouteInput.Blank(sort),
            RouteInput.Blank(q),
            MissingFilterForm.Read(filters),
            menusHeld ?? false,
            fresh ?? false);

        try
        {
            return TypedResults.Ok(await planner.PlanAsync(request, context, ct).ConfigureAwait(false));
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CatalogueReadContained(_log, WhisparrSyncLog.Classify(failure));
            return TypedResults.Ok(
                RefusedPage(
                    MissingRefusalKind.ProviderUnreachable, planner.ProviderName(context.Source)));
        }
    }

    // A figure that cannot be answered is null, so the host draws no badge.
    private async Task<Results<Ok<MissingCountView>, BadRequest, ForbiddenProblem>>
        ReadMissingCountAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            ProviderEndpointPort endpoints,
            MissingPagePlanner planner,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayRead(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        var (context, _) = MissingContextOf(
            await targets.ResolveAsync(ct).ConfigureAwait(false), endpoints);
        if (context is null)
        {
            return TypedResults.Ok(NoCount);
        }

        var request = new MissingPageRequest(
            entityKind,
            coveId,
            Page: 1,
            RouteInput.MissingPerPage,
            Sort: null,
            TitleSearch: null,
            MissingFilterForm.Read(null),
            MenusAlreadyHeld: true);

        try
        {
            return TypedResults.Ok(await planner.CountAsync(request, context, ct).ConfigureAwait(false));
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CatalogueReadContained(_log, WhisparrSyncLog.Classify(failure));
            return TypedResults.Ok(NoCount);
        }
    }

    // No measurement, which draws no badge rather than a zero.
    private static MissingCountView NoCount => new(null);

    // Null beside the refusal where no connection is configured, or where the instance did not say
    // which metadata source it reads: without the source no identifier can be resolved.
    private static (MissingPageContext? Context, MissingRefusalKind Refusal) MissingContextOf(
        WhisparrTarget? target, ProviderEndpointPort endpoints)
        => target switch
        {
            null => (null, MissingRefusalKind.NoInstanceConnected),
            { Source: { } source } => (
                new MissingPageContext(
                    source, endpoints.Resolve(source), target.Instance, target.PageAddress),
                MissingRefusalKind.None),
            _ => (null, MissingRefusalKind.WhisparrCatalogueNotRead),
        };

    private static MissingPageView RefusedPage(MissingRefusalKind refusal, string? providerName)
        => new(
            Cards: [],
            CatalogueSize: 0,
            InstanceCatalogueCount: 0,
            ProviderCatalogueCount: null,
            ExcludedCount: 0,
            UnmatchedVideos: null,
            refusal,
            Facets: [],
            providerName);

    // A page size above the bound is refused, not clamped. Clamping would answer a different page
    // from the one asked for, under a range the caller would read as the range it named.
    private static bool TryReadPaging(int? page, int? perPage, out int readPage, out int readPerPage)
    {
        readPage = page ?? 1;
        readPerPage = perPage ?? RouteInput.MissingPerPage;
        return readPage >= 1 && readPerPage >= 1 && readPerPage <= RouteInput.MaxMissingPerPage;
    }
}
