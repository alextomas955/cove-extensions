using System.Net;
using Cove.Core.Auth;
using Cove.Core.Entities;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingJobRouteTests
{
    // Cove's job list shows the description alone.
    [Theory]
    [InlineData("studio/1", MissingJobs.Ticked, "monitor", 100, "Monitor: 100 scenes of Studio 1")]
    [InlineData("studio/1", MissingJobs.Ticked, "unmonitor", 1, "Unmonitor: 1 scene of Studio 1")]
    [InlineData("performer/1", MissingJobs.Ticked, "search", 2, "Search: 2 scenes of Performer 2")]
    [InlineData("studio/1", MissingJobs.Ticked, "exclude", 2, "Exclude: 2 scenes of Studio 1")]
    [InlineData("studio/1", MissingJobs.Ticked, "removeExclusion", 1, "Remove exclusion: 1 scene of Studio 1")]
    [InlineData("studio/1", MissingJobs.MonitorAll, null, 0, "Monitor: every listed scene of Studio 1")]
    [InlineData("performer/1", MissingJobs.UnmonitorAll, null, 0, "Unmonitor: every listed scene of Performer 2")]
    [InlineData("studio/404", MissingJobs.Ticked, "monitor", 1, "Monitor: 1 scene of one studio")]
    public async Task ThePressIsAnsweredWithOneJobAndNothingIsSentBeforeItRuns(
        string entity, string route, string? verb, int ticked, string description)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        var queued = await host.PostAsync<JobEnqueued>(
            $"entity/{entity}/missing/{route}", verb is null ? null : Body(verb, ticked));

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(new JobEnqueued("job-1"), queued);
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
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Authorization.Denied.Add((EntityKinds.Studio, 1));
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.StudiosRead, RoutePermissions.UseKey);

        var answered = await host.PostRawAsync("entity/studio/1/missing/" + route, Body("monitor", 1));

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // Whisparr would download the scenes the user excluded.
    [Theory]
    [InlineData(MissingJobs.MonitorAll)]
    [InlineData(MissingJobs.UnmonitorAll)]
    public async Task EveryExcludedSceneIsNotAListToMonitorOrUnmonitor(string route)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        var answered = await host.PostRawAsync($"entity/studio/1/missing/{route}?filters=tag:a,status:excluded");

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // No page lists more scenes than this, and the job sends a request for each.
    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(1, " ")]
    [InlineData(1, "a ")]
    [InlineData(1, null, 129)]
    public async Task ASelectionNoPageCanMakeIsRefusedAndNoJobIsQueued(
        int ticked, string? id = null, int length = 1)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var ids = Enumerable.Range(0, ticked).Select(at => id ?? new string('a', length) + (length == 1 ? $"{at}" : ""));

        var answered = await host.PostRawAsync(
            $"entity/studio/1/missing/{MissingJobs.Ticked}", new { providerSceneIds = ids, verb = "monitor" });

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    private static object Body(string verb, int ticked)
        => new { providerSceneIds = Enumerable.Range(0, ticked).Select(at => $"a{at}"), verb };
}
