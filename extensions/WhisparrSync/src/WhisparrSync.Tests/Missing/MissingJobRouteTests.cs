using System.Net;
using Cove.Core.Auth;
using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

// What the three routes answer before their job runs, and how that job reads in Cove's job list.
public sealed class MissingJobRouteTests
{
    // Cove's job list shows the description alone.
    [Theory]
    [InlineData("studio/1", MissingJobs.Ticked, "monitor", 100, "Monitor 100 scenes, Studio 1")]
    [InlineData("studio/1", MissingJobs.Ticked, "unmonitor", 1, "Unmonitor 1 scene, Studio 1")]
    [InlineData("performer/1", MissingJobs.Ticked, "search", 2, "Search 2 scenes, Performer 2")]
    [InlineData("studio/1", MissingJobs.MonitorAll, null, 0, "Monitor every listed scene, Studio 1")]
    [InlineData("performer/1", MissingJobs.UnmonitorAll, null, 0, "Unmonitor every listed scene, Performer 2")]
    [InlineData("studio/404", MissingJobs.Ticked, "monitor", 1, "Monitor 1 scene, one studio")]
    public async Task ThePressIsAnsweredWithOneJobAndNothingIsSentBeforeItRuns(
        string entity, string route, string? verb, int ticked, string description)
    {
        await using var host = await StartAsync();

        var queued = await host.PostAsync<MissingBulkEnqueued>(
            $"entity/{entity}/missing/{route}", verb is null ? null : Body(verb, ticked));

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(new MissingBulkEnqueued("job-1", MissingRefusalKind.None), queued);
        Assert.Equal(("[Whisparr Sync] " + description, true), (job.Description, job.Exclusive));
        Assert.Equal(
            $"ext:{host.Extension.Id}:" + (verb is null ? "missing-monitor-all" : "missing-bulk"), job.Type);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData(MissingJobs.Ticked)]
    [InlineData(MissingJobs.MonitorAll)]
    [InlineData(MissingJobs.UnmonitorAll)]
    public async Task AStudioCoveHidesFromTheCallerIsRefusedAndNoJobIsQueued(string route)
    {
        await using var host = await StartAsync();
        host.Authorization.Denying(EntityKinds.Studio, 1);
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.StudiosRead, Permissions.ExtensionsConfigure);

        var answered = await MissingJobs.PostAsync(host, "entity/studio/1/missing/" + route, Body("monitor", 1));

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // No page lists more scenes than this, and the job sends a request for each.
    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(1, " ")]
    [InlineData(1, "a ")]
    [InlineData(1, null, 129)]
    [InlineData(1, null, 1, "nothing")]
    public async Task ASelectionNoPageCanMakeIsRefusedAndNoJobIsQueued(
        int ticked, string? id = null, int length = 1, string kind = "studio")
    {
        await using var host = await StartAsync();
        var ids = Enumerable.Range(0, ticked).Select(at => id ?? new string('a', length) + (length == 1 ? $"{at}" : ""));

        var answered = await MissingJobs.PostAsync(
            host, $"entity/{kind}/1/missing/{MissingJobs.Ticked}", new { providerSceneIds = ids });

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The list of a tag is a part of the whole library, so nothing limits how many scenes it has.
    [Theory]
    [InlineData(MissingJobs.MonitorAll)]
    [InlineData(MissingJobs.UnmonitorAll)]
    public async Task EveryListedSceneOfATagIsRefusedAndNoJobIsQueued(string route)
    {
        await using var host = await StartAsync();

        var answered = await MissingJobs.PostAsync(host, "entity/tag/1/missing/" + route);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await ExampleLibrary.StartAsync(held: true);
        Assert.True((await host.GetAsync<SetupCheckView>("setup")).Ready);
        host.Whisparr.Forget();
        return host;
    }

    private static object Body(string verb, int ticked)
        => new { providerSceneIds = Enumerable.Range(0, ticked).Select(at => $"a{at}"), verb };
}
