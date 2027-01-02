using System.Net;
using System.Net.Http.Json;
using Cove.Extensions.Shared;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

public sealed class SceneBatchBoundTests
{
    private static readonly string[] EveryVerb
        = ["sync", "monitor", "unmonitor", "search", "searchBetterFiles", "exclude", "removeExclusion"];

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
            var (most, code) = verb.StartsWith("search", StringComparison.Ordinal) ? (100, "TOO_MANY_SEARCH_IDS") : (1000, "TOO_MANY_IDS");
            var refused = await RefusedAsync(host, "video", verb, most + 1);
            Assert.Equal((code, most), (refused.Code, refused.Max));
            Assert.Empty(host.Jobs.Enqueued);

            Assert.Equal(HttpStatusCode.Accepted, (await PressAsync(host, "video", verb, most)).StatusCode);
            host.Jobs.Enqueued.Clear();
        }
    }

    // Two jobs over the same scenes must not run at the same time.
    [Theory]
    [InlineData("sync", 3, "[Whisparr Sync] Sync my scenes, 3 scenes")]
    [InlineData("monitor", 3, "[Whisparr Sync] Monitor, 3 scenes")]
    [InlineData("unmonitor", 3, "[Whisparr Sync] Unmonitor, 3 scenes")]
    [InlineData("search", 1, "[Whisparr Sync] Search, 1 scene")]
    [InlineData("searchBetterFiles", 6, "[Whisparr Sync] Search for better files, 6 scenes")]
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
