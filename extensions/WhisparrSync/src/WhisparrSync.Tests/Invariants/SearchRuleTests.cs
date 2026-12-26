using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Invariants;

// A search makes Whisparr download, so only a route a reader pressed for one may send it. Every entry
// into the extension is driven to the end of the jobs it starts, and what left for Whisparr is read.
public sealed class SearchRuleTests
{
    private static readonly string[] SearchFlags = ["searchOnAdd", "searchForMovie"];

    [Fact]
    [Trait(SafetyInvariant.Trait, SafetyInvariant.OnlyAnExplicitSearchGrabs)]
    public async Task OnlyTheSearchRoutesSendASearchAndNoAddAsksForOne()
    {
        var sent = new ConcurrentBag<(RouteCase Case, SentRequest Write)>();
        var failed = new ConcurrentBag<string>();
        await Parallel.ForEachAsync(EveryRequest(), Ct, async (drive, _) =>
        {
            await using var host = await ExampleLibrary.StartAsync(drive.Held, drive.Monitored);
            using var request = drive.Case.Request(host, drive.Kind);
            using var answered = await host.Http.SendAsync(request, Ct);
            await host.RunJobsAsync();
            foreach (var write in host.Whisparr.Writes)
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
                $"{MissingMonitorAllJob.JobId}: Nothing was monitored. Cove could not read the list of missing scenes.",
                $"{MissingMonitorAllJob.JobId}: Nothing was unmonitored. Cove could not read the list of missing scenes.",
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
    [Trait(SafetyInvariant.Trait, SafetyInvariant.OnlyAnExplicitSearchGrabs)]
    public async Task WhatRunsWithoutAReaderSendsNoSearch()
    {
        var walked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = await WhisparrSyncHost.StartAsync(clock: new WakesAtOnce());
        var folder = await host.FinishSetupAsync();
        host.Renamer.Install();
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            LinkAfterScan = new LinkAfterScanMark { AddedAtUtc = DateTimeOffset.UnixEpoch, FileId = 0 },
        });
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio);
        await host.AddFileAsync(
            folder + "/owned/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene, studio));
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));
        host.Whisparr.Holds(host.Whisparr.Knows(
            ExampleLibrary.OtherScene, ExampleLibrary.Studio, [ExampleLibrary.Performer]));
        host.Whisparr.Answering = sent =>
        {
            if (sent.Is(HttpMethod.Get, "history"))
            {
                walked.TrySetResult();
            }

            return null;
        };

        await DeliverAsync(host, folder);
        await host.EndLibraryScanAsync();
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var worker = host.Extension.RunAsync(host.Services, stopping.Token);
        await walked.Task.WaitAsync(TimeSpan.FromMinutes(1), Ct);
        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker);
        await host.RunJobsAsync();

        // Both jobs ran to the end and handed Whisparr their file.
        Assert.Equal(
            [ReflectOwnedJob.AddedFilesJobId, ReflectOwnedJob.DownloadsJobId],
            host.Jobs.GetAllJobs()
                .Where(job => job.Status == JobStatus.Completed)
                .Select(job => job.Type.Split(':')[^1])
                .Order());
        Assert.Equal(2, host.Whisparr.Scenes.Count(scene => scene["hasFile"]!.GetValue<bool>()));

        // The worker reports a step that failed and goes on to the next.
        Assert.DoesNotContain(host.Log.Lines, line => line.Level >= LogLevel.Warning);

        Assert.Contains(host.Whisparr.Writes, ShowsPerformers);

        Assert.DoesNotContain(host.Whisparr.Writes, IsSearch);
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

    private static async Task DeliverAsync(WhisparrSyncHost host, string folder)
    {
        Directory.CreateDirectory(folder + "/arrived");
        await File.WriteAllTextAsync(folder + "/arrived/scene.mp4", "an invented download", Ct);
        var secret = host.Whisparr.Notifications.Single()["fields"]!.AsArray()
            .Single(field => field!["name"]!.GetValue<string>() == "headers")!["value"]![0]!["value"]!;
        using var delivery = new HttpRequestMessage(HttpMethod.Post, host.Route("callback"))
        {
            Content = JsonContent.Create(new
            {
                eventType = "Download",
                movie = new { stashId = ExampleLibrary.OtherScene, itemType = "Scene" },
                movieFile = new { path = WhisparrDouble.RootFolder + "/arrived/scene.mp4", size = 20 },
            }),
        };
        delivery.Headers.Add(NotificationPort.SecretHeaderName, secret.GetValue<string>());
        using var answered = await host.Http.SendAsync(delivery, Ct);
        answered.EnsureSuccessStatusCode();
    }

    private static bool IsSearch(SentRequest write)
        => CommandOf(write)?.EndsWith("Search", StringComparison.Ordinal) is true;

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

    private sealed class WakesAtOnce : TimeProvider
    {
        public override ITimer CreateTimer(
            TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            => System.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
