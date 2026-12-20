using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

// Every page a person opens asks on load. While the held setup reading says Whisparr is unreachable,
// each read answers the refusal its route gives an instance it could not reach, and sends nothing.
public sealed class WhisparrAccessHeldUnreachableTests
{
    [Theory]
    [InlineData("GET", "/entity/studio/1/missing", null, "refusal", "whisparrCatalogueNotRead")]
    [InlineData("GET", "/entity/studio/1/missing/count", null, "count", null)]
    [InlineData("GET", "/scene/1", null, "refusal", "didNotReachWhisparr")]
    [InlineData("POST", "/library/studio/status", """{"coveIds":[1]}""", "refusal", "instanceUnreachable")]
    public async Task AReadWhileTheHeldReadingSaysWhisparrIsUnreachableSendsNothing(
        string method, string tail, string? body, string member, string? expected)
    {
        await using var host = await MonitorHost.CreateAsync(setup: MonitorHost.Unreachable);
        await host.Http.GetAsync(host.SetupRoute, TestCt);

        using var request = new HttpRequestMessage(new HttpMethod(method), host.RouteUnder(tail))
        {
            Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json"),
        };
        var answered = await host.Http.SendAsync(request, TestCt);

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        var view = JsonNode.Parse(await answered.Content.ReadAsStringAsync(TestCt))!;
        Assert.Equal(expected, view[member]?.GetValue<string>());
        Assert.Empty(host.Client.Verbs);
    }

    // Whisparr coming back writes no setting, so nothing drops the held reading. A reader who has
    // started Whisparr asks for the setup to be read again, and the read after it reaches Whisparr.
    [Fact]
    public async Task AReaderWhoAsksForTheSetupAgainReachesWhisparrOnTheNextRead()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            setup: MonitorHost.Unreachable);
        await host.Http.GetAsync(host.SetupRoute, TestCt);
        host.Setup = MonitorHost.Ready;
        host.Client.ReadingStashDb();

        var again = await host.Http.PostAsync(host.RouteUnder("/setup/read-again"), null, TestCt);
        var read = await host.Http.GetAsync(host.RouteUnder("/entity/studio/1/monitoring"), TestCt);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Contains(nameof(IWhisparrClient.ReadMetadataSourceAsync), host.Client.Verbs);
    }

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;
}
