using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Api;

internal static class DestinationRuleEndpoints
{
    private const string LibraryPathsRoute = "/library-paths";
    private const string OrphanedRulesRoute = "/orphaned-rules";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        routes.MapGet(LibraryPathsRoute,
            (IRenamerDataPort port) => TypedResults.Ok(new LibraryPathsView(port.LibraryRoots)))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .RequireCovePermission(Permissions.FilesRead)
            .WithName("RenamerGetLibraryPaths")
            .WithSummary("List the library paths Cove is configured with")
            .WithDescription(
                "The roots a destination rule may send files to. Host configuration, not library data.");

        routes.MapGet(OrphanedRulesRoute,
            (OptionsStore options, IExtensionServiceScopeFactory scopes, CancellationToken ct)
                => OrphanedRulesAsync(options, scopes, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerGetOrphanedRules")
            .WithSummary("List routing rules whose entity no longer exists")
            .WithDescription(
                "Answered by the server because a browser cannot tell a deleted entity from one this viewer may not read.");
    }

    // Elevated, because a caller who may not see a studio would otherwise be told that it is gone. Only ids from
    // the saved rules are returned.
    internal static async Task<Ok<OrphanedRulesView>> OrphanedRulesAsync(
        OptionsStore options, IExtensionServiceScopeFactory scopes, CancellationToken ct)
    {
        var saved = await options.LoadAsync(ct);
        int[] studioIds = [.. saved.StudioDestinations.Keys];
        int[] tagIds = [.. saved.TagDestinations.Keys];

        if (studioIds.Length == 0 && tagIds.Length == 0)
        {
            return TypedResults.Ok(new OrphanedRulesView([], []));
        }

        (int[] missingStudios, int[] missingTags) = await RunAsSystem.RunInSystemScopeAsync(
            scopes,
            async services =>
            {
                var db = services.GetRequiredService<DbContext>();

                List<int> liveStudios = studioIds.Length == 0
                    ? []
                    : await db.Set<Studio>()
                        .Where(x => studioIds.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct);
                List<int> liveTags = tagIds.Length == 0
                    ? []
                    : await db.Set<Tag>()
                        .Where(x => tagIds.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct);

                return (
                    Studios: studioIds.Except(liveStudios).Order().ToArray(),
                    Tags: tagIds.Except(liveTags).Order().ToArray());
            });

        return TypedResults.Ok(new OrphanedRulesView(missingStudios, missingTags));
    }
}
