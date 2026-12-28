using System.Net.Http.Json;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The job of a selection runs as System, so only the account copied at the request keeps a user off
// a studio that Cove hides from it.
public sealed class BulkCallerReachTests
{
    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("searchAllMonitored")]
    public async Task AStudioCoveHidesFromTheCallerIsLeftOutAndTheOtherIsStillActedOn(string verb)
    {
        await using var host = await StartForAConfiguringCallerAsync(monitored: verb == "unmonitor");
        var hidden = await host.AddStudioAsync(ExampleLibrary.OtherScene, monitored: verb == "unmonitor");
        host.Authorization.Denied.Add((EntityKinds.Studio, hidden));

        var progress = await host.RunSelectionAsync(verb, [hidden, 1]);

        Assert.Equal(
            [
                WhisparrSyncHost.Unit(hidden, JobUnitOutcome.Skipped, RefusalKind.CallerMayNotReachThisEntity),
                WhisparrSyncHost.Unit(1, JobUnitOutcome.Succeeded),
            ],
            progress.Units.Take(2));
        var hiddenId = host.Whisparr.Studios[1]["id"]!.GetValue<int>();
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "studio/" + ExampleLibrary.OtherScene));
        Assert.All(
            host.Whisparr.Writes.Where(write => write.Json!["studioIds"] is not null),
            write => Assert.DoesNotContain(
                hiddenId, write.Json!["studioIds"]!.AsArray().Select(id => id!.GetValue<int>())));

        // Cove hides an entity by the right to read its kind.
        Assert.Equal(
            [(Permissions.StudiosRead, EntityKinds.Studio, hidden), (Permissions.StudiosRead, EntityKinds.Studio, 1)],
            host.Authorization.Asked);
    }

    [Fact]
    public async Task ASelectionTheCallerCanReadNothingOfNeverReachesWhisparr()
    {
        await using var host = await StartForAConfiguringCallerAsync(monitored: false);
        host.Authorization.Denied.Add((EntityKinds.Studio, 1));
        await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb = "monitor", entityIds = new[] { 1 } });

        // Whoever asks for the page next is not who asked for the job.
        host.Caller = WhisparrSyncHost.CallerHolding("*");
        var progress = await host.RunJobsAsync();

        Assert.Equal(
            "Nothing was monitored. 1 studio skipped (no access for your Cove account).", progress.Summaries[^1]);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Route.StartsWith("studio", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("entity/performer/1/monitor", "futureScenes")]
    [InlineData("entity/performer/1/monitor", "allScenes")]
    [InlineData("entity/performer/1/missing/monitor-all", null)]
    public async Task AJobOnOnePerformerDoesNothingOnceItsCallerMayNoLongerSeeThePerformer(string route, string? scope)
    {
        await using var host = await StartForAConfiguringCallerAsync(monitored: false);
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.ExtensionsConfigure, Permissions.PerformersRead);
        (await host.Http.PostAsJsonAsync(host.Route(route), new { scope }, TestContext.Current.CancellationToken))
            .EnsureSuccessStatusCode();
        host.Authorization.Denied.Add((EntityKinds.Performer, 1));
        host.Whisparr.Forget();

        // Whoever asks for a page next is not who asked for the job.
        host.Caller = WhisparrSyncHost.CallerHolding("*");
        var progress = await host.RunJobsAsync();

        Assert.Equal(
            "The account that started this job may no longer see this studio or performer.", progress.Summaries[^1]);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Fact]
    public async Task TheLinkingThatFollowsAJobIsForTheCallerOfThatJob()
    {
        await using var host = await StartForAConfiguringCallerAsync(monitored: false);
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.ExtensionsConfigure, Permissions.PerformersRead);
        await host.PressEntityAsync("monitor", new { scope = "futureScenes" }, "performer");
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Put, "performer/editor"))
            {
                host.Authorization.Denied.Add((EntityKinds.Performer, 1));
            }

            return Task.CompletedTask;
        };

        await host.RunJobsAsync();

        Assert.Equal($"ext:{host.Extension.Id}:link-files", host.LastJob.Type);
        host.AssertFailed("The account that started this job may no longer see this studio or performer.");
    }

    [Fact]
    public async Task ACallerWithEveryRightIsNotAskedAbout()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Authorization.Denied.Add((EntityKinds.Studio, 1));

        var progress = await host.RunSelectionAsync("monitor", [1]);

        Assert.Equal(JobUnitOutcome.Succeeded, progress.Units[0].Outcome);
        Assert.Empty(host.Authorization.Asked);
    }

    private static async Task<WhisparrSyncHost> StartForAConfiguringCallerAsync(bool monitored)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);
        host.Caller = WhisparrSyncHost.CallerHolding(Permissions.ExtensionsConfigure, Permissions.StudiosRead);
        return host;
    }
}
