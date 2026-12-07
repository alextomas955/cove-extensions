using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Providers;

namespace WhisparrSync;

// What a reader asked the catalogue to be narrowed to. Every member travels to the provider
// unchanged, so it narrows the catalogue rather than the page that happened to load. The count
// route binds the same shape and reads only the two members a count depends on.
internal sealed record MissingCountNarrowing(
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters);

// The paging and the sort a page read adds on top of the narrowing a count shares with it.
internal sealed record MissingNarrowing(
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "perPage")] int? PerPage,
    [FromQuery(Name = "sort")] string? Sort,
    [FromQuery(Name = "q")] string? Q,
    [FromQuery(Name = "filters")] string? Filters,
    [FromQuery(Name = "menusHeld")] bool? MenusHeld,
    [FromQuery(Name = "fresh")] bool? Fresh);

public sealed partial class WhisparrSync
{
    private void MapMissingEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(MissingPageRoute,
            ([AsParameters] EntityRoute route, [AsParameters] MissingNarrowing narrowing,
             ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ProviderEndpointPort endpoints, MissingPagePlanner planner, CancellationToken ct)
                => ReadMissingPageAsync(
                    route, narrowing, principal, whisparr, endpoints, planner, ct))
            .WithName("WhisparrSyncGetMissingPage")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        endpoints.MapGet(MissingCountRoute,
            ([AsParameters] EntityRoute route, [AsParameters] MissingCountNarrowing narrowing,
             ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ProviderEndpointPort endpoints, MissingPagePlanner planner, CancellationToken ct)
                => ReadMissingCountAsync(
                    route, narrowing, principal, whisparr, endpoints, planner, ct))
            .WithName("WhisparrSyncGetMissingCount")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        // Answered from the metadata source; the connected instance is not asked.
        endpoints.MapGet(MissingFacetValuesRoute,
            ([AsParameters] EntityRoute route, string facetKey, string? q,
             ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             MissingPagePlanner planner, CancellationToken ct)
                => ReadMissingFacetValuesAsync(
                    route, facetKey, q, principal, whisparr, planner, ct))
            .WithName("WhisparrSyncGetMissingFacetValues")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);
    }

    // The sort, the title search and every facet selection travel to the provider unchanged, so
    // they narrow the catalogue rather than the page that happened to load.
    internal static async Task<Results<Ok<MissingPageView>, BadRequest, ForbiddenProblem>>
        ReadMissingPageAsync(
            EntityRoute route,
            MissingNarrowing narrowing,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ProviderEndpointPort endpoints,
            MissingPagePlanner planner,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(narrowing);
        var (_, coveId) = route;
        var (page, perPage, sort, q, filters, menusHeld, fresh) = narrowing;

        var (_, _, _, log) = whisparr;

        // Re-checked here because the route declaration enforces nothing on a minimal API.
        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind)
            || !TryReadPaging(page, perPage, out var readPage, out var readPerPage))
        {
            return TypedResults.BadRequest();
        }

        var (context, refusal) = await ResolveMissingContextAsync(
                whisparr, endpoints, ct)
            .ConfigureAwait(false);
        if (context is null)
        {
            return TypedResults.Ok(RefusedPage(readPage, readPerPage, refusal, providerName: null));
        }

        var request = new MissingPageRequest(
            entityKind,
            coveId,
            readPage,
            readPerPage,
            Blank(sort),
            Blank(q),
            MissingFilterForm.Read(filters),
            menusHeld ?? false,
            fresh ?? false);

        try
        {
            return TypedResults.Ok(await planner.PlanAsync(request, context, log, ct).ConfigureAwait(false));
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException
            || (failure is TaskCanceledException && !ct.IsCancellationRequested))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return TypedResults.Ok(
                RefusedPage(
                    readPage,
                    readPerPage,
                    MissingRefusalKind.ProviderUnreachable,
                    planner.ProviderName(context.Source)));
        }
    }

    // The catalogue's own size, never the number missing. A size that cannot be answered is null,
    // so the host draws no badge.
    internal static async Task<Results<Ok<MissingCountView>, BadRequest, ForbiddenProblem>>
        ReadMissingCountAsync(
            EntityRoute route,
            MissingCountNarrowing narrowing,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ProviderEndpointPort endpoints,
            MissingPagePlanner planner,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(narrowing);
        var (_, coveId) = route;
        var (q, filters) = narrowing;

        var (_, _, _, log) = whisparr;

        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        var (context, _) = await ResolveMissingContextAsync(
                whisparr, endpoints, ct)
            .ConfigureAwait(false);
        if (context is null)
        {
            return TypedResults.Ok(NoCount);
        }

        var request = new MissingPageRequest(
            entityKind,
            coveId,
            Page: 1,
            MissingPerPage,
            Sort: null,
            Blank(q),
            MissingFilterForm.Read(filters),
            MenusAlreadyHeld: true);

        try
        {
            return TypedResults.Ok(await planner.CountAsync(request, context, ct).ConfigureAwait(false));
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException
            || (failure is TaskCanceledException && !ct.IsCancellationRequested))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return TypedResults.Ok(NoCount);
        }
    }

    // A read of the metadata source alone. The connected instance is asked only which source it
    // reads.
    internal static async Task<Results<Ok<MissingFacetSearchView>, BadRequest, ForbiddenProblem>>
        ReadMissingFacetValuesAsync(
            EntityRoute route,
            string facetKey,
            string? q,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            MissingPagePlanner planner,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(whisparr);
        ArgumentNullException.ThrowIfNull(planner);
        var (_, coveId) = route;
        var (_, credentials, instances, log) = whisparr;

        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind) || string.IsNullOrWhiteSpace(facetKey))
        {
            return TypedResults.BadRequest();
        }

        var fragment = (q ?? string.Empty).Trim();
        if (fragment.Length < MinimumFacetFragment)
        {
            return TypedResults.Ok(
                MissingPagePlanner.NoFacetValues(MissingFacetSearchOutcome.FragmentTooShort));
        }

        try
        {
            var binding = await OutboundPair.BindingAsync(credentials, ct).ConfigureAwait(false);
            var source = binding is null
                ? null
                : await whisparr.Sources.ReadAsync(instances, binding, ct).ConfigureAwait(false);
            if (source is not { } read)
            {
                return TypedResults.Ok(
                    MissingPagePlanner.NoFacetValues(MissingFacetSearchOutcome.NoAnswer));
            }

            return TypedResults.Ok(
                await planner
                    .SearchFacetValuesAsync(
                        new MissingFacetSearchRequest(entityKind, coveId, facetKey, fragment),
                        read,
                        ct)
                    .ConfigureAwait(false));
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException
            || (failure is TaskCanceledException && !ct.IsCancellationRequested))
        {
            WhisparrSyncLog.CatalogueReadContained(log, WhisparrSyncLog.Classify(failure));
            return TypedResults.Ok(
                MissingPagePlanner.NoFacetValues(MissingFacetSearchOutcome.NoAnswer));
        }
    }

    // Two is the shortest fragment that can be a whole value, because a source spells some real
    // tags as two letters. One character would match most of a source's list.
    internal const int MinimumFacetFragment = 2;

    // No measurement, which draws no badge rather than a zero.
    private static MissingCountView NoCount => new(null);

    private const int MissingPerPage = 40;

    // Null beside the refusal where no connection is configured, or where the instance did not say
    // which metadata source it reads: without the source no identifier can be resolved.
    private static async Task<(MissingPageContext? Context, MissingRefusalKind Refusal)>
        ResolveMissingContextAsync(
            WhisparrAccess whisparr,
            ProviderEndpointPort endpoints,
            CancellationToken ct)
    {
        var (options, credentials, instances, _) = whisparr;

        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(endpoints);

        var binding = await OutboundPair.BindingAsync(credentials, ct).ConfigureAwait(false);
        if (binding is null)
        {
            return (null, MissingRefusalKind.NoInstanceConnected);
        }

        if (await whisparr.Sources.ReadAsync(instances, binding, ct).ConfigureAwait(false)
            is not { } source)
        {
            return (null, MissingRefusalKind.WhisparrCatalogueNotRead);
        }

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        return (
            new MissingPageContext(
                binding,
                source,
                endpoints.Resolve(source, stored.MetadataProviderEndpoints),
                instances.Bound(binding)),
            MissingRefusalKind.None);
    }

    private static MissingPageView RefusedPage(
        int page, int perPage, MissingRefusalKind refusal, string? providerName)
        => new(
            Cards: [],
            CatalogueSize: 0,
            SizeIsLowerBound: false,
            InstanceCatalogueCount: 0,
            ProviderCatalogueCount: null,
            page,
            perPage,
            LastPage: 1,
            RangeFrom: 0,
            RangeTo: 0,
            refusal,
            Facets: [],
            Sorts: [],
            SortInForce: null,
            providerName);

    private static string? Blank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    // A page size above the bound is refused, not clamped. Clamping would answer a different page
    // from the one asked for, under a range the caller would read as the range it named.
    private static bool TryReadPaging(int? page, int? perPage, out int readPage, out int readPerPage)
    {
        readPage = page ?? 1;
        readPerPage = perPage ?? MissingPerPage;
        return readPage >= 1 && readPerPage >= 1 && readPerPage <= MissingPerPage;
    }

    // The parse succeeds for an integer that names no member, and every arm reading a kind throws
    // for one it cannot express, so IsDefined is checked too. Without it, route input reaches a
    // throw inside a handler whose declared results hold no failure.
    private static bool TryReadEntity(EntityRoute route, out WhisparrEntityKind entityKind)
        => Enum.TryParse(route.Kind, ignoreCase: true, out entityKind)
            && Enum.IsDefined(entityKind)
            && route.CoveId > 0;
}
