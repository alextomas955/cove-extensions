using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The job of a selection that is monitored or unmonitored: what it leaves in Whisparr, the unit of
// each studio, and the line the reader is told.
public sealed class BulkMonitorJobTests
{
    private const string Third = "11111111-1111-4111-8111-111111111113";

    private const string Fourth = "11111111-1111-4111-8111-111111111114";

    // One of them is selected twice.
    [Fact]
    public async Task EachSelectedStudioIsMonitoredOnceAndCountedByWhatWasDoneForIt()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var added = await host.AddStudioAsync(Third);
        var turnedOn = await host.AddStudioAsync(Fourth, monitored: false);
        var unnamed = await host.Library.StudioAsync();

        var progress = await host.RunSelectionAsync("monitor", [unnamed, 1, added, turnedOn, added], "allScenes");

        Assert.All(host.Whisparr.Studios, studio => Assert.True(studio["monitored"]!.GetValue<bool>()));
        Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "studio"));
        Assert.Equal(
            [
                WhisparrSyncHost.Unit(unnamed, JobUnitOutcome.Skipped, MonitorRefusalKind.NoIdentityInThisNamespace),
                WhisparrSyncHost.Unit(1, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(added, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(turnedOn, JobUnitOutcome.Succeeded),
                new ReportedUnit("linking", JobUnitOutcome.Succeeded, Disposed: true),
            ],
            progress.Units);
        Assert.StartsWith(
            "2 studios monitored, 1 already monitored, 1 skipped. ", progress.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal([5], progress.DeclaredUnitCounts);
    }

    // A selection that ran and found nothing to do is not a failed one. One that Whisparr did not carry
    // out for any studio is.
    [Theory]
    [InlineData("unmonitor", "1 studio unmonitored, 1 already unmonitored, 1 skipped, 1 refused by Whisparr.", JobStatus.Completed)]
    [InlineData(
        "monitor",
        "Nothing was monitored. Whisparr refused the studio. The reason is in Whisparr's System → Log Files.",
        JobStatus.Failed)]
    public async Task ARefusedStudioIsCountedApartFromASkippedOne(string verb, string summary, JobStatus status)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var refused = await host.AddStudioAsync(Third, monitored: verb == "unmonitor");
        var refusedId = host.Whisparr.Studios[^1]["id"]!.GetValue<int>();
        var off = await host.AddStudioAsync(Fourth, monitored: false);
        var absent = await host.AddStudioAsync(ExampleLibrary.OtherScene);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Put, "studio/editor")
            && sent.Json!["studioIds"]![0]!.GetValue<int>() == refusedId
                ? WhisparrDouble.Error()
                : null;

        var progress = await host.RunSelectionAsync(
            verb, verb == "unmonitor" ? [1, off, absent, refused] : [refused]);

        Assert.Equal(summary, progress.Summaries[^1]);
        Assert.Equal(
            WhisparrSyncHost.Unit(refused, JobUnitOutcome.Failed, MonitorRefusalKind.InstanceRefused),
            progress.Units.Last(unit => unit.UnitId != "linking"));
        Assert.Equal(status, host.Jobs.GetAllJobs()[^1].Status);
        Assert.Equal(status == JobStatus.Failed ? summary : null, host.Jobs.GetAllJobs()[^1].Error);

        // Only a monitor starts a step that links files.
        Assert.All(host.Whisparr.Writes, sent => Assert.Equal("PUT studio/editor", sent.ToString()));
    }

    // Whisparr accepts an add and drops the flag. Nobody reads the page of a studio in a selection, so
    // the job reads it back itself.
    [Fact]
    public async Task AnAcceptedAddThatWhisparrDoesNotShowAsMonitoredIsAFailure()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.AnswersAfterAWrite("studio/" + ExampleLibrary.Studio, () =>
        {
            host.Whisparr.Studios[0]["monitored"] = false;
            return null;
        });

        var progress = await host.RunSelectionAsync("monitor", [1]);

        Assert.Equal(
            [
                WhisparrSyncHost.Unit(1, JobUnitOutcome.Failed, MonitorRefusalKind.InstanceDidNotReportTheChange),
                new ReportedUnit("linking", JobUnitOutcome.Skipped, Disposed: true),
            ],
            progress.Units);
        Assert.Equal("0 studios monitored, 1 not confirmed by Whisparr.", progress.Summaries[^1]);
    }

    // The studio and the performer have one id in Cove.
    [Fact]
    public async Task ASelectionOfPerformersMonitorsThePerformers()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "performers", verb = "monitor", entityIds = new[] { 1 } });

        var progress = await host.RunJobsAsync();

        Assert.True(host.Whisparr.Performers[0]["monitored"]!.GetValue<bool>());
        Assert.False(host.Whisparr.Studios[0]["monitored"]!.GetValue<bool>());
        Assert.StartsWith("1 performer monitored. ", progress.Summaries[^1], StringComparison.Ordinal);
    }

    // The scenes Whisparr has already are left as they are, so nothing is asked for again.
    [Fact]
    public async Task AScopeRowMovesAMonitoredStudioToThatScopeInOneWrite()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        var progress = await host.RunSelectionAsync("monitor", [1], "futureScenes");

        Assert.NotNull(host.Whisparr.Studios[0]["afterDate"]);
        Assert.StartsWith("1 studio monitored. ", progress.Summaries[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(
            host.Whisparr.Writes, sent => sent.Json!["name"]?.GetValue<string>() == "RefreshStudios");
    }

    [Theory]
    [InlineData("monitor", "0 studios monitored, 3 not confirmed by Whisparr")]
    [InlineData("monitor", "0 studios monitored, 3 not confirmed by Whisparr", true)]
    [InlineData("searchAllMonitored", "0 studios searched, 3 not confirmed by Whisparr")]
    public async Task ASelectionStopsOnceWhisparrStopsAnsweringAndSaysWhy(
        string verb, string counted, bool stopsPartWay = false)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var studios = new List<int>();
        for (var number = 1; number <= 5; number++)
        {
            studios.Add(await host.AddStudioAsync($"{number:x8}-0000-4000-8000-000000000000"));
        }

        Func<HttpResponseMessage> failing = stopsPartWay ? WhisparrDouble.CutShort : WhisparrDouble.Lost;
        host.Whisparr.Answering = sent
            => sent.Route.StartsWith("studio/", StringComparison.Ordinal) ? failing() : null;

        var progress = await host.RunSelectionAsync(verb, [.. studios]);

        Assert.Equal(3, host.Whisparr.Requests.Select(sent => sent.Route).Distinct().Count(
            route => route.StartsWith("studio/", StringComparison.Ordinal)));
        Assert.Equal(
            counted + ", then Whisparr stopped answering. Check that Whisparr is running.", progress.Summaries[^1]);
        Assert.Equal(
            (JobStatus.Failed,
                "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run this again."),
            (host.Jobs.GetAllJobs()[^1].Status, host.Jobs.GetAllJobs()[^1].Error));
    }

    // A dropped connection is no Whisparr that has stopped, so only a row of them ends the job.
    [Fact]
    public async Task AnAnswerBetweenLostOnesKeepsTheJobGoing()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var lost = new List<int>();
        for (var number = 1; number <= 4; number++)
        {
            lost.Add(await host.AddStudioAsync($"{number:x8}-0000-4000-8000-000000000000"));
        }

        host.Whisparr.Answering = sent
            => sent.Route.StartsWith("studio/0000000", StringComparison.Ordinal) ? WhisparrDouble.Lost() : null;

        var progress = await host.RunSelectionAsync("unmonitor", [lost[0], lost[1], 1, lost[2], lost[3]]);

        Assert.Equal("1 studio unmonitored, 4 not confirmed by Whisparr.", progress.Summaries[^1]);
        Assert.Equal(JobStatus.Completed, host.Jobs.GetAllJobs()[^1].Status);
        Assert.Equal(4, host.Whisparr.Requests.Select(sent => sent.Route).Distinct().Count(
            route => route.StartsWith("studio/0000000", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("monitor", "1 studio monitored, then cancelled.")]
    [InlineData("searchAllMonitored", "Nothing was searched. The job was cancelled.")]
    public async Task ASelectionCancelledPartWayKeepsWhatItDidAndReachesNoLaterStudio(string verb, string summary)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: verb != "monitor");
        var second = await host.AddStudioAsync(Third, monitored: false);
        var third = await host.AddStudioAsync(Fourth, monitored: false);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "studio/" + Third)
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var progress = await host.RunSelectionAsync(verb, [1, second, third], "futureScenes", stopping);

        Assert.Equal(summary, progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Json!["name"]?.GetValue<string>() == "StudiosSearch");
        Assert.DoesNotContain(
            host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "studio/" + Fourth));
    }

    [Fact]
    public async Task ASearchCancelledOnceItIsSentSaysThatWhisparrCanStillStartIt()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: true);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.ToString() == "POST command"
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var progress = await host.RunSelectionAsync("searchAllMonitored", [1], stopping: stopping);

        Assert.Single(host.Whisparr.Writes);
        Assert.Equal("The job was cancelled. Whisparr can still start the search.", progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
    }
}
