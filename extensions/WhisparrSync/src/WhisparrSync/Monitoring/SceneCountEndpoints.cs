using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Providers;

namespace WhisparrSync.Monitoring;

internal static class SceneCountEndpoints
{
    // The user reads the number in a question that they can already answer.
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(10);

    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapPost("/entity/{kind}/scene-count", CountAsync)
            .WithName("WhisparrSyncCountScenes")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

    // Whisparr's own totals are not used: they are zero or partial while it still reads an entity's
    // scenes, and nothing in its answer says so.
    private static async Task<Results<Ok<SceneCountView>, BadRequestProblem>> CountAsync(
        string kind,
        SceneCountRequest request,
        WhisparrTargets targets,
        EntityIdentityPort identities,
        ProviderCatalogueSource catalogues,
        TimeProvider clock,
        CancellationToken ct)
    {
        if (!RouteInput.TryReadKind<WhisparrEntityKind>(kind, out var entityKind))
        {
            return new BadRequestProblem(
                "UNSUPPORTED_ENTITY_TYPE", "This extension does not count the scenes of that kind of entity.");
        }

        if (request.EntityIds is not { } entityIds)
        {
            return new BadRequestProblem("MISSING_ENTITY_IDS", "The request named no entities.");
        }

        if (SelectionInput.RefusalOf(entityIds.Length, SelectionInput.MaxEntityIdsPerRequest, "TOO_MANY_IDS", "entities")
            is { } refused)
        {
            return refused;
        }

        MetadataSource? source = null;
        var counted = await TimeLimit.WithinAsync(LongestWait, clock, async wait =>
        {
            source = (await targets.ResolveAsync(wait).ConfigureAwait(false))?.Source;
            return source is { } read ? await CountAtAsync(read, wait).ConfigureAwait(false) : null;
        }, ct).ConfigureAwait(false);

        return TypedResults.Ok(counted ?? new SceneCountView(null, entityIds.Distinct().Count(), source));

        async Task<SceneCountView?> CountAtAsync(MetadataSource source, CancellationToken ct)
        {
            var named = await identities.ResolveEachAsync(entityKind, entityIds, source, ct).ConfigureAwait(false);
            string[] providerIds = [.. named.Values
                .Select(identity => identity.Value).OfType<string>().Distinct(StringComparer.Ordinal)];

            return providerIds.Length > 0
                && await catalogues(source).CountScenesAsync(entityKind, providerIds, ct).ConfigureAwait(false)
                    is { } count
                    ? new SceneCountView(
                        count.Scenes,
                        named.Values.Count(identity => !count.Counted.Contains(identity.Value)),
                        source)
                    : null;
        }
    }
}
