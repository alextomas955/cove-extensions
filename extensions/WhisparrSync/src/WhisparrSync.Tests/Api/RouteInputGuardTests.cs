using System.Net;
using System.Text;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Api;

public sealed class RouteInputGuardTests
{
    // A number parses as a kind, whether or not one has it. Cove has tags and Whisparr has none. No row in
    // Cove has an id below one.
    [Theory]
    [InlineData("0", "1")]
    [InlineData("1", "1")]
    [InlineData("7", "1")]
    [InlineData("tag", "1")]
    [InlineData("studio", "0")]
    public async Task ARequestForNoStudioOrPerformerIsABadRequestOnEveryRouteAndSendsNothing(string kind, string coveId)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var routes = MountedRoutes.Cases
            .Where(route => route.Route.Contains(coveId == "0" ? "{kind}/{coveId}" : "{kind}", StringComparison.Ordinal))
            .ToList();
        var answered = new List<string>();

        foreach (var route in routes)
        {
            using var request = route.Request(host, kind, coveId);
            using var answer = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
            answered.Add($"{(int)answer.StatusCode} {route}");
        }

        Assert.NotEmpty(routes);
        Assert.Equal(routes.Select(route => $"{(int)HttpStatusCode.BadRequest} {route}"), answered);
        Assert.Empty(host.Whisparr.Requests);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // A number binds to an enum whether or not a member has it. A choice that is left out binds as the
    // first member.
    [Theory]
    [InlineData("entity/studio/1/monitor", """{"scope":7}""")]
    [InlineData("entity/studio/1/scope", """{"scope":7}""")]
    [InlineData("entity/studio/1/missing/track", """{"mode":7}""")]
    [InlineData("entity/studio/1/missing/track", "{}")]
    [InlineData("entity/studio/1/missing/bulk-monitor", """{"verb":7,"providerSceneIds":["a"]}""")]
    [InlineData("entity/studio/1/missing/bulk-monitor", """{"providerSceneIds":["a"]}""")]
    [InlineData("entities/bulk-monitor", """{"verb":7,"entityType":"studio","entityIds":[1]}""")]
    [InlineData("scenes/batch", """{"verb":7,"entityType":"video","coveIds":[1]}""")]
    [InlineData("setup/renaming", """{"action":7}""")]
    [InlineData("setup/renaming", "{}")]
    [InlineData("setup/setting", """{"setting":7}""")]
    [InlineData("setup/setting", "{}")]
    [InlineData("settings", """{"performersInWhisparr":7}""")]
    public async Task AChoiceThatNoMemberNamesIsABadRequestAndSendsNothing(string below, string body)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        using var request = new HttpRequestMessage(below is "settings" ? HttpMethod.Put : HttpMethod.Post, host.Route(below))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        using var answer = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
        Assert.Empty(host.Jobs.Enqueued);
    }
}
