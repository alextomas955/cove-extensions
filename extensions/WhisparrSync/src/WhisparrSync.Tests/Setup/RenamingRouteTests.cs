using System.Net;
using System.Net.Http.Json;
using Cove.Core.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Setup;

public sealed class RenamingRouteTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Every page asks the two routes a reader is answered on, and a reading asks Whisparr. A write
    // there would let any viewer change it.
    [Fact]
    public async Task AReaderChangesNothingInWhisparrOnAnySetupRoute()
    {
        var instance = new NamingInstance(scenes: true);
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead),
            bytes: instance.Handler,
            checkedOver: Answering());
        host.Extensions.Install();

        var read = await host.Http.GetFromJsonAsync<SetupCheckView>(host.SetupRoute, TestCt);
        Assert.Equal(
            SetupFailureReason.RenamingOn,
            read!.Items.Single(item => item.Kind is SetupCheckKind.Renaming).Reason);
        Assert.Equal(HttpStatusCode.OK, await PostAsync(host, "/setup/read-again"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(host, "/setup/check"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(host, "/setup/renaming", "acknowledge"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(host, "/setup/renaming", "leaveOff"));
        Assert.Equal(HttpStatusCode.Forbidden, await PostAsync(host, "/setup/renaming", "turnBackOn"));

        Assert.All(
            instance.Handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
    }

    // The second reading is taken only where the first is out of date.
    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public async Task ACheckAskedForByAPersonWhoMayConfigureTurnsRenamingOffAndSaysSo(
        bool scenes, int readings)
    {
        var instance = new NamingInstance(scenes: scenes);
        await using var host = await MonitorHost.CreateAsync(
            bytes: instance.Handler, checkedOver: Answering());
        host.Extensions.Install();

        var answered = await SendAsync(host, "/setup/check", null);
        var view = await answered.Content.ReadFromJsonAsync<SetupCheckView>(TestCt);

        Assert.Equal(new RenamingFlags(false, false), instance.Flags);
        Assert.Equal(new WhisparrRenamingView(true, false, scenes, false), view!.Renaming);
        Assert.Equal(
            SetupCheckState.Passed,
            view.Items.Single(item => item.Kind is SetupCheckKind.Renaming).State);
        Assert.Equal(readings, host.SetupReadings);
    }

    // Anything asked after the connection check takes a whole request timeout of its own.
    [Fact]
    public async Task ACheckOfAWhisparrThatDoesNotAnswerAsksNothingAfterTheConnection()
    {
        var instance = new NamingInstance(scenes: true);
        await using var host = await MonitorHost.CreateAsync(
            bytes: instance.Handler,
            checkedOver: StatusRecordingHandler.ReachingNothing().Tester());
        host.Extensions.Install();

        var answered = await SendAsync(host, "/setup/check", null);
        var view = await answered.Content.ReadFromJsonAsync<SetupCheckView>(TestCt);

        Assert.Equal(SetupFailureReason.Unreachable, view!.Items[0].Reason);
        Assert.Empty(instance.Handler.Requests);
    }

    [Fact]
    public async Task ThePersonAcknowledgesTheChangeAndTurnsItBackOnOnceRenamerIsOff()
    {
        var instance = new NamingInstance(movies: true);
        await using var host = await MonitorHost.CreateAsync(
            bytes: instance.Handler, checkedOver: Answering());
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

    [Fact]
    public async Task SavingTheConnectionTurnsRenamingOffAndSavingAnotherSettingAsksNothing()
    {
        var instance = new NamingInstance(scenes: true);
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        using var gate = new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance);
        using var tables = new ExtensionTables().Holding("http://whisparr:6969", "a-key");
        var whisparr = instance.Access(options, tables.Credentials);
        var renaming = RenamerHost.WithRenamer().Renaming(whisparr, gate);

        await SaveAsync(new WhisparrSyncSettingsSaveRequest(Connection: null, LinkAfterScan: true));
        Assert.Empty(instance.Handler.Requests);

        await SaveAsync(new WhisparrSyncSettingsSaveRequest(
            new WhisparrSyncConnectionSaveRequest("http://whisparr:6969", KeyWriteSignal.Replace, "a-key")));
        Assert.Equal(new RenamingFlags(false, false), instance.Flags);

        Task SaveAsync(WhisparrSyncSettingsSaveRequest request)
            => global::WhisparrSync.WhisparrSync.SaveSettingsAsync(
                request,
                FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure),
                whisparr,
                gate,
                TimeProvider.System,
                renaming,
                TestCt);
    }

    private static ConnectionTester Answering() => StatusRecordingHandler.Reporting("5.0.0.320").Tester();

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
