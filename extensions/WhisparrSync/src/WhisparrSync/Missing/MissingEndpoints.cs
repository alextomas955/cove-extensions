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
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>The routes the Missing tab reads its page and its count from.</summary>
internal sealed class MissingEndpoints(
    WhisparrTargets targets,
    ProviderEndpointPort endpoints,
    MissingPagePlanner planner,
    MissingSetReader sets,
    ILogger<MissingEndpoints> log)
{
    internal const string CountRoute = "/entity/{kind}/{coveId}/missing/count";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/entity/{kind}/{coveId}/missing",
            ([AsParameters] EntityRoute route, [AsParameters] MissingNarrowing narrowing,
             ICurrentPrincipalAccessor principal, MissingEndpoints missing, CancellationToken ct)
                => missing.ReadPageAsync(route, narrowing, principal, ct))
            .WithName("WhisparrSyncGetMissingPage")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        endpoints.MapGet(CountRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal,
             MissingEndpoints missing, CancellationToken ct)
                => missing.ReadCountAsync(route, principal, ct))
            .WithName("WhisparrSyncGetMissingCount")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    // The sort, the title search and every facet selection travel to the provider unchanged, so
    // they narrow the catalogue rather than the page that happened to load.
    private async Task<Results<Ok<MissingPageView>, BadRequest, ForbiddenProblem>>
        ReadPageAsync(
            EntityRoute route,
            MissingNarrowing narrowing,
            ICurrentPrincipalAccessor principal,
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

        var (context, refusal) = MissingPageContext.Of(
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
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return TypedResults.Ok(
                RefusedPage(
                    MissingRefusalKind.ProviderUnreachable, planner.ProviderName(context.Source)));
        }
    }

    // A figure that cannot be answered is null, so the host draws no badge.
    private async Task<Results<Ok<MissingCountView>, BadRequest, ForbiddenProblem>>
        ReadCountAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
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

        var (context, _) = MissingPageContext.Of(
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
            return TypedResults.Ok(await sets.CountAsync(request, context, ct).ConfigureAwait(false));
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return TypedResults.Ok(NoCount);
        }
    }

    // No measurement, which draws no badge rather than a zero.
    private static MissingCountView NoCount => new(null);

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
