using System.Net;
using System.Text;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

public sealed class RouteInputGuardTests
{
    // The number parses as a kind and names none of them. Cove has tags and Whisparr has none. No row in
    // Cove has an id below one.
    [Theory]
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

    // A number binds to an enum whether or not a member has it.
    [Theory]
    [InlineData("entity/studio/1/monitor", """{"scope":7}""")]
    [InlineData("entity/studio/1/scope", """{"scope":7}""")]
    [InlineData("entity/studio/1/missing/track", """{"mode":7}""")]
    [InlineData("entity/studio/1/missing/bulk-monitor", """{"verb":7,"providerSceneIds":["a"]}""")]
    [InlineData("entities/bulk-monitor", """{"verb":7,"entityType":"studio","entityIds":[1]}""")]
    [InlineData("scenes/batch", """{"verb":7,"entityType":"video","coveIds":[1]}""")]
    [InlineData("setup/renaming", """{"action":7}""")]
    [InlineData("setup/setting", """{"setting":7}""")]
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
