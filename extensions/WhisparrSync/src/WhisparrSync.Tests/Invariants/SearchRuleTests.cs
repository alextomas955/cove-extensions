using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Invariants;

// A search makes Whisparr download, so only a route the user pressed for one may send it. Every
// entry into the extension is driven to the end of the jobs it starts, and what left for Whisparr
// is read.
public sealed class SearchRuleTests
{
    private static readonly string[] SearchFlags = ["searchOnAdd", "searchForMovie"];

    [Fact]
    public async Task OnlyTheSearchRoutesSendASearchAndNoAddAsksForOne()
    {
        var sent = new ConcurrentBag<(RouteCase Case, SentRequest Write)>();
        var failed = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(EveryRequest(), Ct, async (drive, _) =>
        {
            await using var host = await ExampleLibrary.StartAsync(drive.Held, drive.Monitored);
            if (drive.Held && drive.Case.ToString().Contains("searchBetterFiles", StringComparison.Ordinal))
            {
                // It searches only for a file that can get better.
                host.Whisparr.TakesBetterFiles();
                host.Whisparr.HoldsFileBelowTheCutoff(host.Whisparr.SceneRow(ExampleLibrary.OwnedScene));
            }

            using var request = drive.Case.Request(host, drive.Kind);
            using var answered = await host.Http.SendAsync(request, Ct);
            await host.RunJobsAsync();
            foreach (var write in host.Whisparr.Requests.Where(IsSearch).Union(host.Whisparr.Writes))
            {
                sent.Add((drive.Case, write));
            }

            foreach (var job in host.Jobs.GetAllJobs().Where(job => job.Status != JobStatus.Completed))
            {
                failed.Add($"{job.Type.Split(':')[^1]}: {job.Error}");
            }
        });

        Assert.Equal(
            MountedRoutes.Cases.Where(route => route.Searches).Select(route => route.ToString()).Order(),
            sent.Where(one => IsSearch(one.Write)).Select(one => one.Case.ToString()).Distinct().Order());
        Assert.All(sent, one => Assert.False(AsksForASearch(one.Write.Json), $"{one.Case} sent {one.Write.Body}"));

        // Each job ran to its end. These have no list to work on until the entity is in Whisparr.
        Assert.Equal(
            [
                $"{MissingBulkJob.ListJobId}: Nothing was monitored. Cove could not read the list of scenes. Try again.",
                $"{MissingBulkJob.ListJobId}: Nothing was unmonitored. Cove could not read the list of scenes. Try again.",
            ],
            failed.Distinct().Order());

        // An add that was never sent would hold the rule over nothing.
        Assert.All(
            ["studio", "performer", "movie"],
            added => Assert.Contains(sent, one => one.Write.Is(HttpMethod.Post, added)
                && SearchFlags.Any(flag => Flags(one.Write.Json, flag).Any())));
        Assert.Contains(sent, one => ShowsPerformers(one.Write));
    }

    // What Cove or Whisparr starts, with nobody at the screen: a finished download, a library scan,
    // and the background worker.
    [Fact]
    public async Task WhatRunsWithoutAReaderSendsNoSearch()
    {
        await using var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        var folder = await host.FinishSetupAsync();
        host.Renamer.Install();
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            LinkAfterScan = LinkAfterScanMark.TurnedOnAt(DateTimeOffset.UnixEpoch),
        });
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio);
        await host.AddFileAsync(
            folder + "/owned/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene, studio));
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));
        host.Whisparr.Holds(host.Whisparr.Knows(
            ExampleLibrary.OtherScene, ExampleLibrary.Studio, [ExampleLibrary.Performer]));

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            ExampleLibrary.OtherScene, WhisparrDouble.RootFolder + "/arrived/scene.mp4", host.Clock.GetUtcNow()));
        await host.EndLibraryScanAsync();
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();

        // The job ran to the end and handed Whisparr the file of the library.
        Assert.EndsWith(
            LinkAddedFilesJob.JobId,
            Assert.Single(host.Jobs.GetAllJobs(), job => job.Status == JobStatus.Completed).Type,
            StringComparison.Ordinal);
        Assert.Single(host.Whisparr.Writes, write => CommandOf(write) == "ManualImport");

        // The worker reports a step that failed and goes on to the next.
        Assert.DoesNotContain(host.Log.Lines, line => line.Level >= LogLevel.Warning);

        Assert.Contains(host.Whisparr.Writes, ShowsPerformers);

        Assert.DoesNotContain(host.Whisparr.Requests, IsSearch);
        Assert.All(host.Whisparr.Writes, write => Assert.False(AsksForASearch(write.Json), write.Body));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Against a Whisparr that holds nothing yet, one that monitors it all and one that holds it all
    // unmonitored, because each skips what another sends.
    private static IEnumerable<(bool Held, bool Monitored, RouteCase Case, string Kind)> EveryRequest()
        => from holding in new (bool Held, bool Monitored)[] { (false, false), (true, true), (true, false) }
           from route in MountedRoutes.Cases
           from kind in route.Kinds
           select (holding.Held, holding.Monitored, route, kind);

    // A read of the releases asks every indexer too, and the other request downloads one.
    private static bool IsSearch(SentRequest sent)
        => CommandOf(sent)?.EndsWith("Search", StringComparison.Ordinal) is true || sent.Route == "release";

    // The write that puts hidden performers on Whisparr's lists. A refresh of them follows it.
    private static bool ShowsPerformers(SentRequest write)
        => write.Is(HttpMethod.Put, "performer/editor") && write.Json!["visibility"] is not null;

    private static string? CommandOf(SentRequest write)
        => write.Is(HttpMethod.Post, "command") ? write.Json!["name"]!.GetValue<string>() : null;

    private static bool AsksForASearch(JsonNode? body)
        => SearchFlags.Any(flag => Flags(body, flag).Any(set => set.GetValueKind() == JsonValueKind.True));

    private static IEnumerable<JsonNode> Flags(JsonNode? body, string name)
        => body switch
        {
            JsonObject row => row
                .Where(member => member.Key == name && member.Value is not null)
                .Select(member => member.Value!)
                .Concat(row.SelectMany(member => Flags(member.Value, name))),
            JsonArray rows => rows.SelectMany(row => Flags(row, name)),
            _ => [],
        };
}
