using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// Every page a person opens asks on load. While the held setup reading says Whisparr is unreachable,
// each read answers the refusal its route gives an instance it could not reach, and sends nothing.
public sealed class WhisparrAccessHeldUnreachableTests
{
    private static readonly SetupCheckView Unreachable = new(
        false,
        DateTimeOffset.UnixEpoch,
        [
            new SetupCheckItem(
                SetupCheckKind.Connection,
                SetupCheckState.Failed,
                null,
                SetupFailureReason.Unreachable,
                null),
        ]);

    [Theory]
    [InlineData("GET", "/entity/studio/1/missing", null, "refusal", "whisparrCatalogueNotRead")]
    [InlineData("GET", "/entity/studio/1/missing/count", null, "count", null)]
    [InlineData("GET", "/scene/1", null, "refusal", "didNotReachWhisparr")]
    [InlineData("POST", "/library/studio/status", """{"coveIds":[1]}""", "refusal", "instanceUnreachable")]
    public async Task AReadWhileTheHeldReadingSaysWhisparrIsUnreachableSendsNothing(
        string method, string tail, string? body, string member, string? expected)
    {
        await using var host = await MonitorHost.CreateAsync(setup: Unreachable);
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

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;
}
