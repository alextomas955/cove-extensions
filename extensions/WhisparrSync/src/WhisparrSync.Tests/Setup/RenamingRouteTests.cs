using System.Net;
using System.Net.Http.Json;
using Cove.Core.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

public sealed class RenamingRouteTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The two routes a reader is answered on send nothing either: every page asks them, so a write
    // there would let any viewer change Whisparr.
    [Fact]
    public async Task AReaderChangesNothingInWhisparrOnAnySetupRoute()
    {
        var instance = new NamingInstance(scenes: true);
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead), bytes: instance.Handler);
        host.Extensions.Install();

        var read = await host.Http.GetAsync(host.RouteUnder("/setup"), TestCt);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await PostAsync(host, "/setup/read-again"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(host, "/setup/check"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(host, "/setup/renaming", "acknowledge"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(host, "/setup/renaming", "turnBackOn"));

        Assert.Empty(instance.Handler.Requests);
    }

    [Fact]
    public async Task ACheckAskedForByAPersonWhoMayConfigureTurnsRenamingOffFirst()
    {
        var instance = new NamingInstance(scenes: true);
        await using var host = await MonitorHost.CreateAsync(bytes: instance.Handler);
        host.Extensions.Install();

        Assert.Equal(HttpStatusCode.OK, await PostAsync(host, "/setup/check"));

        Assert.Equal(new RenamingFlags(false, false), instance.Flags);
    }

    [Fact]
    public async Task ThePersonAcknowledgesTheChangeAndTurnsItBackOnOnceRenamerIsOff()
    {
        var instance = new NamingInstance(movies: true);
        await using var host = await MonitorHost.CreateAsync(bytes: instance.Handler);
        host.Extensions.Install();
        await PostAsync(host, "/setup/check");

        Assert.Equal(
            """{"outcome":"done","renaming":{"renamerActive":true,"renameMoviesTurnedOff":true,"renameScenesTurnedOff":false,"acknowledged":true}}""",
            await ActAsync(host, "acknowledge"));
        Assert.Equal(
            """{"outcome":"renamerActive","renaming":{"renamerActive":true,"renameMoviesTurnedOff":true,"renameScenesTurnedOff":false,"acknowledged":true}}""",
            await ActAsync(host, "turnBackOn"));

        await host.Extensions.DisableAsync();
        Assert.Equal(
            """{"outcome":"done","renaming":{"renamerActive":false,"renameMoviesTurnedOff":false,"renameScenesTurnedOff":false,"acknowledged":false}}""",
            await ActAsync(host, "turnBackOn"));
        Assert.Equal(new RenamingFlags(true, false), instance.Flags);
    }

    // The settings page tests an address before it saves it and the stored one after. Only the
    // second is the instance Cove works with.
    [Fact]
    public async Task ConnectingTurnsRenamingOffAndATestOfAnUnsavedAddressDoesNot()
    {
        var instance = new NamingInstance(scenes: true);
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        var credentials = ExtensionTables.HoldingTheTestInstance();
        var runner = new ConnectionTestRunner(
            StatusRecordingHandler.Reporting("5.0.0.320").Tester(),
            options,
            gate,
            credentials,
            TimeProvider.System);
        var renaming = new WhisparrRenaming(
            new WhisparrAccess(
                options,
                credentials,
                instance.Source,
                new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
                SetupHolds.HoldingNothing(),
                NullLogger.Instance),
            RenamerHost.WithRenamer().Presence,
            gate);

        await TestAsync(new ConnectionTestRequest("http://whisparr:6969", "a-key"));
        Assert.Empty(instance.Handler.Requests);

        await TestAsync(new ConnectionTestRequest(null, null));
        Assert.Equal(new RenamingFlags(false, false), instance.Flags);

        Task TestAsync(ConnectionTestRequest request)
            => global::WhisparrSync.WhisparrSync.ConnectionTestAsync(
                request,
                FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure),
                runner,
                renaming,
                TestCt);
    }

    private static async Task<HttpStatusCode> PostAsync(
        MonitorHost host, string route, string? action = null)
        => (await SendAsync(host, route, action)).StatusCode;

    private static async Task<string> ActAsync(MonitorHost host, string action)
        => await (await SendAsync(host, "/setup/renaming", action)).Content.ReadAsStringAsync(TestCt);

    private static Task<HttpResponseMessage> SendAsync(MonitorHost host, string route, string? action)
        => host.Http.PostAsync(
            host.RouteUnder(route),
            action is null ? null : JsonContent.Create(new { action }),
            TestCt);
}
