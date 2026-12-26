using System.Net;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// One sync of the library: the folder each scene is added at, and what Cove's job list is told on the way.
public sealed class SyncLibraryRunTests
{
    private const string First = "00000000-0000-4000-8000-000000000001";

    private const string Second = "00000000-0000-4000-8000-000000000002";

    private const string Third = "00000000-0000-4000-8000-000000000003";

    // Whisparr renames, replaces and deletes in the folder of a scene, so no two scenes share one.
    [Fact]
    public async Task TwoScenesInOneLibraryFolderAreEachAddedAtAFolderOfTheirOwn()
    {
        await using var host = await StartAsync(First, Second);

        var ran = await SyncAsync(host);

        Assert.Equal(
            "2 scenes added. 2 folders created, 2 files linked, 2 imported by Whisparr.", ran.Summaries[^1]);
        var library = host.Configuration.CovePaths[0].Path;
        var links = WhisparrSyncHost.LinksIn(library);
        Assert.Equal(2, links.Count);
        foreach (var scene in host.Whisparr.Scenes)
        {
            var link = Assert.Single(
                links, link => InWhisparr(library, link[..link.LastIndexOf('/')]) == scene["path"]!.GetValue<string>());
            Assert.True(WhisparrSyncHost.IsOneFile($"{library}/shared/{scene["foreignId"]}.mp4", link));
            Assert.Equal(InWhisparr(library, link), scene["movieFile"]!["path"]!.GetValue<string>());
        }
    }

    // Cove refuses a count given after the first unit starts, writes a line of its own when the last unit
    // ends, and keeps a unit until it is disposed. The first scene has its id in two spellings of the one
    // source, and is offered for each.
    [Fact]
    public async Task EachOfferIsOneUnitOfTheCountAndTheRunHasTheLastWord()
    {
        await using var host = await StartAsync(First, Second, Third);
        await using (var db = host.NewContext())
        {
            db.Add(new VideoRemoteId { VideoId = 1, Endpoint = "https://stashdb.org/graphql", RemoteId = First });
            await db.SaveChangesAsync(Ct);
        }

        host.Whisparr.Answering = sent =>
            (sent.Is(HttpMethod.Post, "movie") && sent.Json!["foreignId"]!.GetValue<string>() == Third)
                || (sent.Is(HttpMethod.Post, "command") && host.Whisparr.SceneFiles.Count > 0)
                ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
                : null;
        await PressAsync(host);
        var progress = new InOrder();

        await host.Jobs.RunQueuedAsync(progress, Ct);

        Assert.Equal(["count 4", "unit", "unit", "unit", "unit"], progress.Calls.Take(5));
        Assert.Equal("summary", progress.Calls[^1]);
        Assert.Equal(
            [
                new ReportedUnit(First, JobUnitOutcome.Succeeded, "Scene 1 of 4", Disposed: true),
                new ReportedUnit(First, JobUnitOutcome.Skipped, "Scene 2 of 4", Disposed: true),
                new ReportedUnit(Second, JobUnitOutcome.Succeeded, "Scene 3 of 4", Disposed: true),
                new ReportedUnit(Third, JobUnitOutcome.Failed, "Scene 4 of 4", Disposed: true),
                new ReportedUnit("linking", JobUnitOutcome.Failed, null, Disposed: true),
            ],
            progress.Kept.Units);
        Assert.StartsWith(
            "2 scenes added, 1 already in Whisparr, 1 refused by Whisparr. ",
            progress.Kept.Summaries[^1],
            StringComparison.Ordinal);
    }

    // Cove gives a job with a count of zero no ending.
    [Fact]
    public async Task ALibraryWithNoIdGivesNoCountAndSaysWhy()
    {
        await using var host = await StartAsync();
        await host.AddFileAsync(
            host.Configuration.CovePaths[0].Path + "/shared/unknown.mp4", await host.Library.SceneAsync());

        var ran = await SyncAsync(host);

        Assert.Empty(ran.DeclaredUnitCounts);
        Assert.Empty(ran.Units);
        Assert.StartsWith(
            "Nothing was added. No video in your library has an ID from the metadata source Whisparr uses.",
            ran.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ACancelledRunKeepsWhatItAddedAndSaysSo()
    {
        await using var host = await StartAsync(First, Second, Third);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "exclusions") && sent.Query("stashId") == Second
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var ran = await SyncAsync(host, stopping);

        Assert.StartsWith("1 scene added, then cancelled. ", ran.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
        var scene = Assert.Single(host.Whisparr.Scenes);
        Assert.Equal((First, true), (scene["foreignId"]!.GetValue<string>(), scene["hasFile"]!.GetValue<bool>()));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The files of all of them are in one folder of the library.
    private static async Task<WhisparrSyncHost> StartAsync(params string[] scenes)
    {
        var host = await WhisparrSyncHost.StartAsync();
        var library = await host.FinishSetupAsync();
        foreach (var scene in scenes)
        {
            host.Whisparr.Knows(scene);
            await host.AddFileAsync($"{library}/shared/{scene}.mp4", await host.Library.SceneAsync(scene));
        }

        await host.HoldSetupAsync();
        return host;
    }

    private static async Task PressAsync(WhisparrSyncHost host)
        => Assert.NotNull((await host.PostAsync<SyncEnqueued>("sync/run", new { alsoMonitor = false })).JobId);

    private static async Task<RecordingJobProgress> SyncAsync(
        WhisparrSyncHost host, CancellationTokenSource? stopping = null)
    {
        await PressAsync(host);
        return await host.RunJobsAsync(stopping);
    }

    private static string InWhisparr(string library, string path)
        => WhisparrDouble.RootFolder + path[library.Length..];

    // Keeps the order of the calls beside what each of them said.
    private sealed class InOrder : IJobProgress
    {
        public List<string> Calls { get; } = [];

        public RecordingJobProgress Kept { get; } = new();

        public void Report(double progress, string? subTask = null) => Kept.Report(progress, subTask);

        public void SetSummary(string summary)
        {
            Calls.Add("summary");
            Kept.SetSummary(summary);
        }

        public void DeclareUnitCount(int totalUnits)
        {
            Calls.Add($"count {totalUnits}");
            Kept.DeclareUnitCount(totalUnits);
        }

        public IJobUnit StartUnit(string unitId, string? label = null)
        {
            Calls.Add("unit");
            return Kept.StartUnit(unitId, label);
        }
    }
}
