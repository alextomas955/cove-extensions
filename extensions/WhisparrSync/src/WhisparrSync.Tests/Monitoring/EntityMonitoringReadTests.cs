using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// What the page of a studio or performer is told about it. Whisparr is asked each time the page opens.
public sealed class EntityMonitoringReadTests
{
    private const string Gate = "2026-09-03";

    // A performer has no scope, whatever date its own entry carries. Whisparr spells an absent date as a
    // member that holds null.
    [Theory]
    [InlineData("studio", ExampleLibrary.Studio, null, MonitorScope.AllScenes)]
    [InlineData("studio", ExampleLibrary.Studio, Gate, MonitorScope.FutureScenes)]
    [InlineData("performer", ExampleLibrary.Performer, Gate, null)]
    [InlineData("performer", ExampleLibrary.Performer, null, null)]
    public async Task AMonitoredEntityReadsWithItsScopeAndItsPageInWhisparr(
        string kind, string foreignId, string? afterDate, MonitorScope? scope)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        (kind == "studio" ? host.Whisparr.Studios : host.Whisparr.Performers)[0]["afterDate"] = afterDate;

        var view = await host.ReadEntityAsync(kind);

        Assert.Equal(
            (true, true, MonitorRefusalKind.None, scope),
            (view.Present, view.Monitored, view.Refusal, view.Scope));
        Assert.Equal($"http://whisparr:6969/{kind}/{foreignId}", view.WhisparrUrl);
        Assert.Equal(
            $"GET {kind}/{foreignId}", Assert.Single(host.Whisparr.Requests).ToString());
    }

    // Track only leaves the flag on and wants no new scene: Whisparr reads the catalogue and takes
    // nothing from it.
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public async Task AStudioThatWantsNoNewScenesReadsAsNotMonitoredAndWithNoScope(
        bool monitored, bool wantsNew, bool readsCatalogue)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);
        host.Whisparr.Studios[0]["whisparrMonitorNewItems"] = wantsNew;
        host.Whisparr.Studios[0]["afterDate"] = Gate;

        var view = await host.ReadEntityAsync();

        Assert.Equal((true, false, null), (view.Present, view.Monitored, view.Scope));
        Assert.Equal(readsCatalogue, view.ReadsCatalogue);
    }

    [Theory]
    [InlineData("""{"id":1,"monitored":true}""", true, MonitorScope.AllScenes)]
    [InlineData("""{"id":1,"monitored":false}""", false, null)]
    [InlineData("", false, null)]
    [InlineData("not json at all", false, null)]
    [InlineData("[]", false, null)]
    [InlineData("\"a string\"", false, null)]
    public async Task AnAnswerThatIsNoStudioHasNoScopeAndOneThatNamesNoDateHasTheWiderOne(
        string answer, bool monitored, MonitorScope? scope)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "studio/" + ExampleLibrary.Studio)
            ? WhisparrDouble.Json(HttpStatusCode.OK, answer)
            : null;

        var view = await host.ReadEntityAsync();

        Assert.Equal((monitored, scope), (view.Monitored, view.Scope));
        Assert.Equal(MonitorRefusalKind.None, view.Refusal);
    }

    [Fact]
    public async Task AStudioWhisparrDoesNotHoldReadsAsNotMonitoredAndHasNoPage()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);

        Assert.Equal(
            EntityMonitoringView.State(WhisparrEntityKind.Studio, present: false, monitored: false, scope: null),
            await host.ReadEntityAsync());
    }

    [Theory]
    [InlineData("config/metadatasource")]
    [InlineData("studio/" + ExampleLibrary.Studio)]
    public async Task AReadThatGetsNoAnswerSaysWhisparrWasNotReached(string lost)
    {
        await using var host = await StartWithAnOpenSourceAsync();
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, lost);

        Assert.Equal(MonitorRefusalKind.DidNotReachWhisparr, (await host.ReadEntityAsync()).Refusal);
    }

    // The source says which of the entity's links names it. An answer that names a source Cove does not
    // read is no refusal of Whisparr's.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "", MonitorRefusalKind.InstanceRefused)]
    [InlineData(
        HttpStatusCode.OK, """{"sceneMetadataSource":"somewhereElse"}""", MonitorRefusalKind.MetadataSourceNotRead)]
    public async Task AReadWhoseSourceIsNotNamedSaysWhy(
        HttpStatusCode status, string answer, MonitorRefusalKind refusal)
    {
        await using var host = await StartWithAnOpenSourceAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "config/metadatasource")
            ? WhisparrDouble.Json(status, answer)
            : null;

        Assert.Equal(refusal, (await host.ReadEntityAsync()).Refusal);
    }

    // A page opens with several reads, and each would wait for an instance that is off. A key that was
    // turned down came from an instance that answers, so that read is sent.
    [Theory]
    [InlineData(true, MonitorRefusalKind.DidNotReachWhisparr, 0)]
    [InlineData(false, MonitorRefusalKind.None, 1)]
    public async Task OnlyASetupReadingThatFoundWhisparrOffKeepsTheReadFromBeingSent(
        bool off, MonitorRefusalKind refusal, int sent)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Unreachable = off;
        host.Whisparr.Answering = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        Assert.False((await host.GetAsync<SetupCheckView>("setup")).Ready);
        host.Whisparr.Unreachable = false;
        host.Whisparr.Answering = null;
        host.Whisparr.Forget();

        var view = await host.ReadEntityAsync();

        Assert.Equal(refusal, view.Refusal);
        Assert.Equal(sent, host.Whisparr.Requests.Count);
    }

    // Whisparr is asked for its source on each read until it has locked it.
    private static async Task<WhisparrSyncHost> StartWithAnOpenSourceAsync()
    {
        var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.MetadataSource["locked"] = false;
        await host.HoldSetupAsync();
        return host;
    }
}
