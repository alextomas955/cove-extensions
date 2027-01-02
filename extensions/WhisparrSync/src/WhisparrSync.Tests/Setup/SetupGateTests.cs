using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Setup;

public sealed class SetupGateTests
{
    private const string Detail =
        "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook "
        + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A run has only its one line, so that line says what to do.
    [Theory]
    [InlineData(
        SetupFailureReason.Unreachable,
        "Nothing was changed. Cove could not reach Whisparr. Check that Whisparr is running.")]
    [InlineData(
        SetupFailureReason.KeyRejected,
        "Nothing was changed. Whisparr refused the API key. Copy the key from Whisparr's Settings → General "
            + "into Settings → Extensions → Whisparr Sync.")]
    [InlineData(
        SetupFailureReason.VersionTooOld,
        "Nothing was changed. Whisparr is too old for Whisparr Sync. Update Whisparr to the latest version.")]
    public async Task ARunSaysWhyTheConnectionFailed(
        SetupFailureReason reason, string expected)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Forget();
        (await PostAsync(host, "sync/run", "{}")).EnsureSuccessStatusCode();
        host.Whisparr.Unreachable = reason is SetupFailureReason.Unreachable;
        if (reason is SetupFailureReason.VersionTooOld)
        {
            host.Whisparr.SystemStatus["version"] = WhisparrDouble.TooOldVersion;
        }
        else
        {
            host.Whisparr.Answering = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        await host.RunJobsAsync();

        var run = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal((JobStatus.Failed, expected), (run.Status, run.Error));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("entity/studio/1/monitor")]
    [InlineData("entity/studio/1/sync-scenes")]
    [InlineData("scene/1/add")]
    [InlineData("entity/studio/1/missing/" + ExampleLibrary.OtherScene + "/search")]
    [InlineData("sync/run")]
    [InlineData("entities/bulk-monitor", """{"entityType":"studios","verb":"monitor","entityIds":[1]}""")]
    public async Task ARouteThatChangesWhisparrIsRefusedAndSendsNothingWhileSetupIsIncomplete(
        string below, string body = "{}")
    {
        await using var host = await UnfinishedAsync();
        // Earlier on the checklist than the webhook, and later in the order the user fixes them.
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = false;

        var answered = await PostAsync(host, below, body);

        var problem = await RefusalAsync(answered);
        Assert.Equal(("SETUP_INCOMPLETE", Detail), (problem.Code, problem.Detail));
        AssertNothingWasDone(host);
    }

    // The checks describe the Whisparr they read, so one connected between them and the request is
    // unchecked.
    [Theory]
    [InlineData("entity/studio/1/monitor")]
    [InlineData("scene/1/add")]
    public async Task AnActionCheckedAgainstAnotherAddressIsRefusedAndSendsNothing(string below)
    {
        await using var host = await UnfinishedAsync();
        await RegisterAsync(host);
        host.Whisparr.Forget();
        host.Whisparr.AtTheEndOfTheChecks(() => host.MoveConnectionAsync("http://elsewhere:6969"));

        var answered = await PostAsync(host, below, "{}");

        Assert.Equal("CONNECTION_CHANGED", (await RefusalAsync(answered)).Code);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Address.Host == "elsewhere");
        AssertNothingWasDone(host);
    }

    // Registering is how the callback check is made to pass.
    [Fact]
    public async Task RegisteringTheCallbackPassesTheGateWhenOnlyTheCallbackCheckFailed()
    {
        await using var host = await UnfinishedAsync();

        var answered = await RegisterAsync(host);

        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.Single(host.Whisparr.Notifications);
    }

    [Fact]
    public async Task RegisteringTheCallbackIsRefusedWhileTheConnectionCheckFails()
    {
        await using var host = await UnfinishedAsync();
        host.Whisparr.Unreachable = true;

        var answered = await RefusalAsync(await RegisterAsync(host));

        Assert.Equal(
            (
                "WHISPARR_UNREACHABLE",
                "Nothing was changed. Cove could not reach Whisparr. Check that Whisparr is running."),
            (answered.Code, answered.Detail));
        AssertNothingWasDone(host);
    }

    // The read and the check are how the user finds out what to fix.
    [Fact]
    public async Task TheReadingIsServedWhileSetupIsIncomplete()
    {
        await using var host = await UnfinishedAsync();

        Assert.False((await host.GetAsync<SetupCheckView>("setup")).Ready);
        Assert.False((await host.PostAsync<SetupCheckView>("setup/check")).Ready);
    }

    private static async Task<WhisparrSyncHost> UnfinishedAsync()
    {
        var host = await ExampleLibrary.StartAsync(held: false);
        host.Whisparr.Notifications.Clear();
        host.Whisparr.Forget();
        return host;
    }

    private static void AssertNothingWasDone(WhisparrSyncHost host)
    {
        Assert.Empty(host.Whisparr.Writes);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static async Task<ExtensionProblemDetails> RefusalAsync(HttpResponseMessage answered)
    {
        Assert.Equal(HttpStatusCode.Conflict, answered.StatusCode);
        return (await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(Ct))!;
    }

    private static Task<HttpResponseMessage> RegisterAsync(WhisparrSyncHost host)
        => host.Http.PostAsJsonAsync(
            host.Route("callback/register"), new { callbackAddress = "http://cove:9999" + host.Route("callback") }, Ct);

    private static Task<HttpResponseMessage> PostAsync(WhisparrSyncHost host, string below, string body)
        => host.Http.PostAsync(
            host.Route(below), new StringContent(body, Encoding.UTF8, "application/json"), Ct);
}
