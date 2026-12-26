using System.Net;
using System.Net.Http.Json;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// What the route takes a selection for, and what the job checks again when it starts.
public sealed class SceneBatchBoundTests
{
    private static readonly string[] EveryVerb
        = ["add", "monitor", "unmonitor", "search", "exclude", "removeExclusion"];

    // The selections are too large as well, so what is missing is said before the size.
    [Theory]
    [InlineData("video", null, 1001, "MISSING_VERB")]
    [InlineData("video", "monitor", null, "MISSING_ENTITY_IDS")]
    [InlineData("video", "monitor", 0, "NOTHING_SELECTED")]
    [InlineData("videos", "monitor", 2, "UNSUPPORTED_ENTITY_TYPE")]
    [InlineData("studios", "monitor", 2, "UNSUPPORTED_ENTITY_TYPE")]
    [InlineData("performers", "monitor", 2, "UNSUPPORTED_ENTITY_TYPE")]
    public async Task ARequestThatNamesNothingToDoStartsNoJob(string type, string? verb, int? scenes, string code)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);

        Assert.Equal(code, (await RefusedAsync(host, type, verb, scenes)).Code);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // A search asks every indexer Whisparr has for each scene, so fewer scenes are taken for it.
    [Fact]
    public async Task ASelectionIsTakenUpToTheMostItsVerbAllows()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);

        foreach (var verb in EveryVerb)
        {
            var (most, code) = verb == "search" ? (100, "TOO_MANY_SEARCH_IDS") : (1000, "TOO_MANY_IDS");
            var refused = await RefusedAsync(host, "video", verb, most + 1);
            Assert.Equal((code, most), (refused.Code, refused.Max));
            Assert.Empty(host.Jobs.Enqueued);

            Assert.Equal(HttpStatusCode.Accepted, (await PressAsync(host, "video", verb, most)).StatusCode);
            host.Jobs.Enqueued.Clear();
        }
    }

    // Two jobs over the same scenes must not run at the same time.
    [Theory]
    [InlineData("add", 3, "[Whisparr Sync] Add, 3 scenes")]
    [InlineData("monitor", 3, "[Whisparr Sync] Monitor, 3 scenes")]
    [InlineData("unmonitor", 3, "[Whisparr Sync] Unmonitor, 3 scenes")]
    [InlineData("search", 1, "[Whisparr Sync] Search, 1 scene")]
    [InlineData("exclude", 3, "[Whisparr Sync] Exclude, 3 scenes")]
    [InlineData("removeExclusion", 3, "[Whisparr Sync] Remove exclusion, 3 scenes")]
    public async Task TheJobIsNamedForItsVerbAndItsSizeAndRunsAlone(string verb, int scenes, string named)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);

        (await PressAsync(host, "video", verb, scenes)).EnsureSuccessStatusCode();

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(
            ("ext:" + host.Extension.Id + ":scene-batch", named, true), (job.Type, job.Description, job.Exclusive));
    }

    // The job can wait behind others for a long time after the route checked the setup.
    [Theory]
    [InlineData(
        false,
        "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook check failed. Finish the "
            + "setup in Settings → Extensions → Whisparr Sync.")]
    [InlineData(
        true, "Nothing was changed. Cove could not reach Whisparr. Check that Whisparr is running.")]
    public async Task AJobThatFindsTheSetupNoLongerReadyChangesNothingAndSaysWhy(bool whisparrIsOff, string said)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true, monitored: false);
        (await PressAsync(host, "video", "monitor", 1)).EnsureSuccessStatusCode();
        host.Whisparr.Notifications.Clear();
        host.Whisparr.Unreachable = whisparrIsOff;
        host.Whisparr.Forget();

        var ran = await host.RunJobsAsync();

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(said, Assert.Single(ran.Summaries));
        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal((JobStatus.Failed, said), (job.Status, job.Error));
    }

    private static async Task<ExtensionProblemDetails> RefusedAsync(
        WhisparrSyncHost host, string type, string? verb, int? scenes)
    {
        var answered = await PressAsync(host, type, verb, scenes);
        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        return (await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(
            TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PressAsync(
        WhisparrSyncHost host, string type, string? verb, int? scenes)
        => host.Http.PostAsJsonAsync(
            host.Route("scenes/batch"),
            new { entityType = type, verb, coveIds = scenes is { } count ? Enumerable.Range(1, count) : null },
            TestContext.Current.CancellationToken);
}
