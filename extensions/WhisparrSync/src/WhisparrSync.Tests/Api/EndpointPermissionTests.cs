using System.Net;
using System.Text.Json;
using Cove.Core.Auth;
using Cove.Plugins;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Api;

// Cove refuses a caller by what a route declares, before the handler runs. This host makes no such
// check, so what a route declares is compared here, and the end-to-end permission spec shows Cove refuse.
public sealed class EndpointPermissionTests
{
    // Cove lets any signed-in account call a route that declares nothing, so a route missing from the
    // table is one that needs no permission.
    [Fact]
    public async Task EveryMountedRouteDeclaresTheTierWrittenDownForItAndOnlyTheCallbackIsAnonymous()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        Assert.Equal(
            MountedRoutes.Cases.Select(route => (route.Mounted, Declaration(route.Tier))).Distinct().Order(),
            host.Routes.Select(route => (Mounted(route, host), Declared(route))).Order());
        Assert.Equal("POST callback", Assert.Single(MountedRoutes.Cases, route => route.Tier == RouteTier.Secret).Mounted);
    }

    // What a route cannot declare, its handler checks: the secret of a delivery, and whether the caller
    // may read the one entity. Null is a request with no principal at all, and the empty text an account
    // with no permission.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(RoutePermissions.UseKey)]
    [InlineData(RoutePermissions.UseKey + "," + Permissions.StudiosRead)]
    [InlineData(RoutePermissions.UseKey + "," + Permissions.PerformersRead)]
    public async Task ACallerAHandlerRefusesCausesNothing(string? permissions)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var held = permissions?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];
        var caller = permissions is null ? null : WhisparrSyncHost.CallerHolding(held);
        var asked = MountedRoutes.Cases
            .Where(route => route.ChecksEntity || route.Tier == RouteTier.Secret)
            .SelectMany(route => route.Kinds.Select(kind => (Route: route, Kind: kind)))
            .ToList();
        var admitted = asked
            .Where(one => one.Route.ChecksEntity
                && held.Contains(one.Kind == "studio" ? Permissions.StudiosRead : Permissions.PerformersRead))
            .ToList();

        // Refused first, because the others change what is stored.
        foreach (var (route, kind) in asked.Except(admitted))
        {
            await HoldAReadingWhereOneIsRequiredAsync(host, route);
            var before = await StoredAsync(host);

            var answered = await AnswerAsync(host, route, kind, caller);

            Assert.True(
                answered == (route.Tier == RouteTier.Secret ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden),
                $"{route} for a {kind} answered {(int)answered}");
            Assert.Empty(host.Whisparr.Requests);
            Assert.Empty(host.Jobs.Enqueued);
            Assert.Equal(before, await StoredAsync(host));
        }

        foreach (var (route, kind) in admitted)
        {
            var answered = await AnswerAsync(host, route, kind, caller);
            Assert.True(
                answered is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden),
                $"{route} for a {kind} answered {(int)answered}");
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A route that needs a finished setup reads Whisparr before its handler runs. The reading is taken
    // here, so what is counted is the handler's own.
    private static async Task HoldAReadingWhereOneIsRequiredAsync(WhisparrSyncHost host, RouteCase route)
    {
        host.Caller = WhisparrSyncHost.CallerHolding("*");
        await host.PutAsync<WhisparrSyncSettingsSaveResult>("settings", new { });
        if (host.Routes.Single(mounted => Mounted(mounted, host) == route.Mounted).Metadata
            .GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Any(answer => answer.StatusCode == StatusCodes.Status409Conflict))
        {
            Assert.True((await host.GetAsync<SetupCheckView>("setup")).Ready);
        }

        host.Whisparr.Forget();
    }

    private static async Task<HttpStatusCode> AnswerAsync(
        WhisparrSyncHost host, RouteCase route, string kind, CovePrincipal? caller)
    {
        host.Caller = caller;
        using var request = route.Request(host, kind);
        using var answered = await host.Http.SendAsync(request, Ct);
        return answered.StatusCode;
    }

    private static async Task<string> StoredAsync(WhisparrSyncHost host)
    {
        await using var db = host.NewContext();
        return JsonSerializer.Serialize(new
        {
            settings = (await host.Store.GetAllAsync(Ct)).OrderBy(value => value.Key, StringComparer.Ordinal),
            connections = await db.Set<WhisparrCredentialEntity>().ToListAsync(Ct),
            performers = await db.Set<ListedPerformerEntity>().ToListAsync(Ct),
        });
    }

    private static string Mounted(RouteEndpoint route, WhisparrSyncHost host)
        => $"{Assert.Single(route.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods)} "
            + $"/{route.RoutePattern.RawText!.TrimStart('/')}".Replace(host.Route(""), "", StringComparison.Ordinal);

    private static string Declaration(RouteTier tier)
        => tier switch
        {
            RouteTier.Read => Permissions.VideosRead,
            RouteTier.Use => RoutePermissions.UseKey,
            RouteTier.Configure => Permissions.ExtensionsConfigure,
            RouteTier.UseOrConfigure => $"Any of {RoutePermissions.UseKey},{Permissions.ExtensionsConfigure}",
            RouteTier.ReadOrConfigure => $"Any of {Permissions.VideosRead},{Permissions.ExtensionsConfigure}",
            RouteTier.ReadAndConfigure => $"All of {Permissions.VideosRead},{Permissions.ExtensionsConfigure}",
            RouteTier.RemoveDownloads => $"All of {RoutePermissions.UseKey},{Permissions.FilesDelete}",
            _ => "anonymous",
        };

    // Cove refuses to mount a route that declares both.
    private static string Declared(RouteEndpoint route)
    {
        var required = route.Metadata.GetMetadata<CovePermissionRequirementMetadata>();
        return (required is { Permissions.Count: > 1 } ? $"{required.Mode} of " : "") + string.Join(',', [
            .. route.Metadata.GetMetadata<CoveAllowAnonymousMetadata>() is null ? [] : new[] { "anonymous" },
            .. required?.Permissions ?? [],
        ]);
    }
}
