using System.Net;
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
}
