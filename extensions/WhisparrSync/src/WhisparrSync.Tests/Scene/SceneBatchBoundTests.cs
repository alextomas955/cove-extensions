using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// Every refusal is asserted against the job service too, so a route that refused a caller and
// enqueued the run anyway fails here.
public sealed class SceneBatchBoundTests
{
    // The spelling the host's selection bar passes for a video selection.
    private const string Videos = "video";

    private const int Bound = 1000;

    // The search verb takes a lower bound, because its cost multiplies outside Cove.
    private const int SearchBound = 100;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The selection is over both bounds, so a route that read the size first answers a bound code
    // instead and fails here.
    [Fact]
    public async Task ABodyNamingNoVerbIsRefusedBeforeTheSizeOfTheSelectionMatters()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""{"entityType":"{{Videos}}","coveIds":{{Ids(Bound + 1)}}}"""));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        var refusal = await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt);
        Assert.Equal("MISSING_VERB", refusal!.Code);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ABodyNamingNoIdsAtAllIsRefused()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(
            $$"""{"entityType":"{{Videos}}","verb":"monitor"}""");

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        var refusal = await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt);
        Assert.Equal("MISSING_ENTITY_IDS", refusal!.Code);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // An empty run in the Job Drawer reads as work that happened.
    [Fact]
    public async Task ASelectionOfNoScenesIsRefusedAsNothingSelected()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(BodyFor("monitor", 0));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        var refusal = await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt);
        Assert.Equal("NOTHING_SELECTED", refusal!.Code);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Theory]
    [InlineData("add")]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("exclude")]
    [InlineData("removeExclusion")]
    public async Task ASelectionOverTheThousandBoundIsRefusedNamingItAndEnqueuesNothing(string verb)
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(BodyFor(verb, Bound + 1));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        var refusal = await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt);
        Assert.Equal("TOO_MANY_IDS", refusal!.Code);
        Assert.Equal(Bound, refusal.Max);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The browser chooses its sentence on the code, so one code for both bounds leaves the lower
    // one undescribable.
    [Fact]
    public async Task ASearchSelectionOverItsOwnBoundIsRefusedUnderItsOwnCodeAndEnqueuesNothing()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(BodyFor("search", SearchBound + 1));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        var refusal = await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt);
        Assert.Equal("TOO_MANY_SEARCH_IDS", refusal!.Code);
        Assert.Equal(SearchBound, refusal.Max);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // A route holding one bound for every verb passes the refusal above and fails here.
    [Fact]
    public async Task ASelectionOverTheSearchBoundIsAcceptedForANonGrabbingVerb()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(BodyFor("add", SearchBound + 1));

        Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
        var accepted = await answered.Content.ReadFromJsonAsync<JobEnqueued>(TestCt);
        Assert.False(string.IsNullOrWhiteSpace(accepted!.JobId));
        Assert.Single(host.Jobs.Enqueued);
    }

    // The refusal above is about the size, not about the verb.
    [Fact]
    public async Task ASearchSelectionAtItsOwnBoundIsEnqueued()
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(BodyFor("search", SearchBound));

        Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
        var enqueued = Assert.Single(host.Jobs.Enqueued);
        Assert.True(enqueued.Exclusive);
        Assert.Equal("ext:" + host.ExtensionId + ":scene-batch", enqueued.Type);
    }

    // The selection bar normalizes the plural to the singular before it matches, so only the
    // singular is addressed.
    [Theory]
    [InlineData("videos")]
    [InlineData("studios")]
    [InlineData("performers")]
    public async Task ASelectionTypeThisRouteDoesNotAddressIsRefused(string entityType)
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""{"entityType":"{{entityType}}","verb":"monitor","coveIds":[1,2]}"""));

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        var refusal = await answered.Content.ReadFromJsonAsync<ExtensionProblemDetails>(TestCt);
        Assert.Equal("UNSUPPORTED_ENTITY_TYPE", refusal!.Code);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The caller holds the tier the scene's own read sits at, so the refusal is the configure gate
    // and not an absent permission.
    [Fact]
    public async Task TheRouteRefusesACallerWithoutTheConfigureTierAndEnqueuesNothing()
    {
        await using var host = await MonitorHost.CreateAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var answered = await host.PostSceneBatchAsync(BodyFor("monitor", 2));

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The job list shows only the description, so it names the row the reader chose.
    [Theory]
    [InlineData("add", 3, "[Whisparr Sync] Add, 3 scenes")]
    [InlineData("monitor", 3, "[Whisparr Sync] Monitor, 3 scenes")]
    [InlineData("unmonitor", 3, "[Whisparr Sync] Unmonitor, 3 scenes")]
    [InlineData("search", 3, "[Whisparr Sync] Search, 3 scenes")]
    [InlineData("search", 1, "[Whisparr Sync] Search, 1 scene")]
    [InlineData("exclude", 3, "[Whisparr Sync] Exclude, 3 scenes")]
    [InlineData("removeExclusion", 3, "[Whisparr Sync] Remove exclusion, 3 scenes")]
    public async Task TheJobDescriptionNamesTheVerbAndTheSelectionSize(
        string verb, int ids, string description)
    {
        await using var host = await MonitorHost.CreateAsync();

        var answered = await host.PostSceneBatchAsync(BodyFor(verb, ids));

        Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
        Assert.Equal(description, Assert.Single(host.Jobs.Enqueued).Description);
    }

    // The job can wait behind others for a long time after the route checked the setup.
    [Fact]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsSendsNothingAndFailsSayingWhy()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        (await host.PostSceneBatchAsync(BodyFor("monitor", 2))).EnsureSuccessStatusCode();
        host.Client.Verbs.Clear();
        host.Setup = MonitorHost.NotReady;

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Empty(host.Client.Verbs);
        Assert.Equal(
            "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook "
                + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
            Assert.Single(progress.Summaries));
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    [Fact]
    public async Task ARunThatStartsWhileWhisparrIsOffSaysThatWhisparrDidNotAnswer()
    {
        var progress = new RecordingJobProgress();
        await using var host = await MonitorHost.CreateAsync();
        (await host.PostSceneBatchAsync(BodyFor("monitor", 2))).EnsureSuccessStatusCode();
        host.Setup = MonitorHost.Unreachable;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.Jobs.RunLastAsync(progress, TestCt));

        Assert.Equal(
            "Nothing was changed. Cove could not reach Whisparr. Check that Whisparr is running.",
            Assert.Single(progress.Summaries));
    }

    private static string BodyFor(string verb, int ids)
        => string.Create(
            CultureInfo.InvariantCulture,
            $$"""{"entityType":"{{Videos}}","verb":"{{verb}}","coveIds":{{Ids(ids)}}}""");

    private static string Ids(int count)
        => "[" + string.Join(',', Enumerable.Range(1, count)) + "]";
}
