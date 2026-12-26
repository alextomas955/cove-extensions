using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Setup;

// Driven through the shipped registration, so a route mapped without the filter is refused nowhere
// and fails here.
public sealed class SetupGateTests
{
    private const string Detail =
        "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook "
        + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A run has only its one line. Where Whisparr is off, no setting has to change.
    [Theory]
    [InlineData(
        SetupFailureReason.Unreachable,
        "Cove could not reach Whisparr. Check that Whisparr is running.")]
    [InlineData(
        SetupFailureReason.KeyRejected,
        "Whisparr Sync setup is not finished. The Whisparr connection check failed. Finish the setup "
            + "in Settings → Extensions → Whisparr Sync.")]
    public void ARunSaysThatWhisparrIsOffOnlyWhereItGaveNoAnswer(
        SetupFailureReason reason, string expected)
        => Assert.Equal(
            expected,
            SetupGate.RunSentence(MonitorHost.Unreachable with
            {
                Items =
                [
                    new SetupCheckItem(
                        SetupCheckKind.Connection, SetupCheckState.Failed, null, reason, null),
                ],
            }));

    private static SetupCheckView FailingAt(SetupCheckKind kind)
        => new(
            false,
            DateTimeOffset.UnixEpoch,
            [
                new SetupCheckItem(
                    SetupCheckKind.Connection,
                    kind is SetupCheckKind.Connection ? SetupCheckState.Failed : SetupCheckState.Passed,
                    null,
                    kind is SetupCheckKind.Connection ? SetupFailureReason.Unreachable : null,
                    null),
                new SetupCheckItem(
                    SetupCheckKind.Callback,
                    kind is SetupCheckKind.Callback ? SetupCheckState.Failed : SetupCheckState.NotRun,
                    null,
                    kind is SetupCheckKind.Callback ? SetupFailureReason.NotRegistered : null,
                    null),
            ],
            MonitorHost.NoRenaming,
            1000,
            100);

    // One route from each refusal vocabulary the routes answered in before the gate: an entity verb,
    // a linking run, a scene verb, a Missing card verb, the library run and a selection job.
    [Theory]
    [InlineData("/entity/studio/{0}/monitor", "{}")]
    [InlineData("/entity/studio/{0}/reflect-owned", null)]
    [InlineData("/scene/{0}/add", null)]
    [InlineData("/entity/studio/{0}/missing/023bacff-8d1d-4f27-bac5-bdaf833f5616/search", null)]
    [InlineData("/sync/run", "{}")]
    [InlineData("/entities/bulk-monitor", """{"entityType":"studios","verb":"monitor","entityIds":[{0}]}""")]
    public async Task ARouteThatChangesWhisparrIsRefusedAndSendsNothingWhileSetupIsIncomplete(
        string tail, string? body)
    {
        await using var host = await MonitorHost.CreateAsync(setup: MonitorHost.NotReady);
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await PostAsync(host, Formatted(tail, studioId), BodyFor(studioId, body));

        Assert.Equal(HttpStatusCode.Conflict, answered.StatusCode);
        var problem = (await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt))!;
        Assert.Equal("SETUP_INCOMPLETE", problem.Code);
        Assert.Equal(Detail, problem.Detail);
        Assert.Empty(host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The checks describe the instance they read, so a connection saved between them and the send
    // leaves the one about to be acted on unchecked.
    [Theory]
    [InlineData("/entity/studio/{0}/monitor", "{}")]
    [InlineData("/scene/{0}/add", null)]
    public async Task AnActionCheckedAgainstAnotherAddressIsRefusedAndSendsNothing(
        string tail, string? body)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.SetupAddress = "http://before-the-save:6969";
        var studioId = await host.SeedIdentifiedStudioAsync();

        var answered = await PostAsync(host, Formatted(tail, studioId), BodyFor(studioId, body));

        Assert.Equal(HttpStatusCode.Conflict, answered.StatusCode);
        var problem = (await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt))!;
        Assert.Equal("CONNECTION_CHANGED", problem.Code);
        Assert.Empty(host.Client.Verbs);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // Registering is how the callback check is made to pass, so a failing callback check cannot
    // refuse it.
    [Fact]
    public async Task RegisteringTheCallbackPassesTheGateWhenOnlyTheCallbackCheckFailed()
    {
        await using var host = await MonitorHost.CreateAsync(setup: FailingAt(SetupCheckKind.Callback));
        host.Client.TakingARegistrationOf(CoveOrigin + "/api/extensions/" + host.ExtensionId + "/callback");

        var answered = await RegisterAsync(host);

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.Contains(nameof(RecordingWhisparrClient.CreateNotificationAsync), host.Client.Verbs);
    }

    [Fact]
    public async Task RegisteringTheCallbackIsRefusedWhileTheConnectionCheckFails()
    {
        await using var host = await MonitorHost.CreateAsync(
            setup: FailingAt(SetupCheckKind.Connection));

        var answered = await RegisterAsync(host);

        Assert.Equal(HttpStatusCode.Conflict, answered.StatusCode);
        Assert.Empty(host.Client.Verbs);
    }

    // The read and the check stay open while setup is incomplete: they are how a reader finds out
    // what to fix.
    [Fact]
    public async Task TheReadingIsServedWhileSetupIsIncomplete()
    {
        await using var host = await MonitorHost.CreateAsync(setup: MonitorHost.NotReady);

        var read = await host.Http.GetFromJsonAsync<SetupCheckView>(host.SetupRoute, TestCt);
        var checkedAgain = await host.Http.PostAsync(host.RouteUnder("/setup/check"), null, TestCt);

        Assert.Equal(MonitorHost.NotReady.Items, read!.Items);
        Assert.Equal(HttpStatusCode.OK, checkedAgain.StatusCode);
    }

    [Fact]
    public async Task ACallerHoldingNothingIsRefusedTheReading()
    {
        await using var host = await MonitorHost.CreateAsync(FakePrincipalAccessor.WithPermissions());

        var answered = await host.Http.GetAsync(host.SetupRoute, TestCt);

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Equal(0, host.SetupReadings);
    }

    // Asking again takes a fresh reading, so a reader who has just changed a setting sees it. A
    // caller who may only read is not one who can have changed it.
    [Fact]
    public async Task CheckingAgainNeedsTheConfigureTier()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var answered = await host.Http.PostAsync(host.RouteUnder("/setup/check"), null, TestCt);

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Equal(0, host.SetupReadings);
    }

    private const string CoveOrigin = "http://cove.test";

    private static async Task<HttpResponseMessage> RegisterAsync(MonitorHost host)
    {
        using var content = new StringContent(
            $$"""{"callbackAddress":"{{CoveOrigin}}"}""", Encoding.UTF8, "application/json");
        return await host.Http.PostAsync(host.RouteUnder("/callback/register"), content, TestCt);
    }

    private static async Task<HttpResponseMessage> PostAsync(
        MonitorHost host, string tail, string? body)
    {
        using var content = body is null
            ? null
            : new StringContent(body, Encoding.UTF8, "application/json");
        return await host.Http.PostAsync(host.RouteUnder(tail), content, TestCt);
    }

    private static string Formatted(string tail, int id)
        => tail.Replace("{0}", id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static string? BodyFor(int id, string? body) => body is null ? null : Formatted(body, id);
}
