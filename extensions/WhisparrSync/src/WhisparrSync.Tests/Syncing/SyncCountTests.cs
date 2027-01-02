using System.Globalization;
using System.Net;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Syncing;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Syncing;

public sealed class SyncCountTests
{
    [Fact]
    public async Task TheCountComparesEachSceneWithWhisparrAndTheJobSaysTheSame()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, 6);
        await host.Library.SceneAsync();
        await host.Library.SceneAsync(Id(1), endpoint: IdentityEndpoint.ThePornDb);
        host.Whisparr.HoldsFile(
            host.Whisparr.Holds(host.Whisparr.Knows(Id(1))), "/config/library/scene.mp4", 1);
        host.Whisparr.Holds(host.Whisparr.Knows(Id(2)));
        host.Whisparr.Holds(host.Whisparr.Knows(Id(3)));

        var said = await CountAsync(host);

        var read = await ReadAsync(host);
        Assert.Equal(
            (NotYetThere: 3, AlreadyThere: 3, WithNoFileRecorded: 2, Skipped: 2),
            (read.View!.NotYetThere, read.View.AlreadyThere, read.View.WithNoFileRecorded, read.View.Skipped));
        Assert.Equal(MetadataSource.StashDb, read.View.Source);
        Assert.False(read.RecountFailed);
        Assert.Equal(
            "3 not yet in Whisparr, 3 already in Whisparr (2 with no file recorded), 2 skipped with no StashDB ID.",
            said);
    }

    [Fact]
    public async Task AMovieIsNotCountedAsAVideoWithNoId()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await AddScenesAsync(host, 1);
        await CountAsync(host);
        var before = (await ReadAsync(host)).View!;
        await host.TakeMovieAsync(host.Whisparr.HoldsMovie());

        await CountAsync(host);

        Assert.Equal(before.Skipped, (await ReadAsync(host)).View!.Skipped);
    }

    // Read from Whisparr each time. A count of Cove's own rows would say the same before a sync and after.
    [Fact]
    public async Task ASecondCountSaysWhatWhisparrTookSinceTheFirst()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, 3);
        await CountAsync(host);
        Assert.Equal(3, (await ReadAsync(host)).View!.NotYetThere);
        host.Whisparr.Holds(host.Whisparr.Knows(Id(1)));
        host.Whisparr.Holds(host.Whisparr.Knows(Id(2)));

        await CountAsync(host);

        var view = (await ReadAsync(host)).View!;
        Assert.Equal((1, 2), (view.NotYetThere, view.AlreadyThere));
    }

    [Fact]
    public async Task TheCountIsOfTheSourceWhisparrTakesItsScenesFrom()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        await host.Library.SceneAsync(Id(1));
        await host.Library.SceneAsync(Id(2), endpoint: IdentityEndpoint.ThePornDb);

        var said = await CountAsync(host);

        var view = (await ReadAsync(host)).View!;
        Assert.Equal((1, 1), (view.NotYetThere, view.Skipped));
        Assert.Equal(MetadataSource.ThePornDb, view.Source);
        Assert.EndsWith("1 skipped with no ThePornDB ID.", said, StringComparison.Ordinal);
    }

    // The library is asked about in parts. A full part is as large as an answer gets, because Whisparr
    // holds every scene in it with its file, and an answer over the size limit is refused. The last part is not full.
    [Fact]
    public async Task ALibraryLargerThanOnePartIsCountedToItsEnd()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, SyncCount.ScenesInOneQuestion + 3);
        for (var held = 1; held <= SyncCount.ScenesInOneQuestion; held++)
        {
            host.Whisparr.HoldsFile(
                host.Whisparr.Holds(host.Whisparr.Knows(Id(held))), $"/config/library/{Id(held)}/scene.mp4", 1);
        }

        await CountAsync(host);

        var view = (await ReadAsync(host)).View!;
        Assert.Equal((3, SyncCount.ScenesInOneQuestion), (view.NotYetThere, view.AlreadyThere));
        Assert.Equal(
            [SyncCount.ScenesInOneQuestion, 3],
            host.Whisparr.Requests.Where(IsPart).Select(sent => sent.Json!.AsArray().Count));
    }

    [Fact]
    public async Task TheJobSaysHowFarTheCountIsAfterEachPart()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, SyncCount.ScenesInOneQuestion + 1000);
        await host.Library.SceneAsync(Id(1), endpoint: IdentityEndpoint.ThePornDb);

        Assert.NotNull((await host.PostAsync<SyncEnqueued>("sync/preview")).JobId);
        var ran = await host.RunJobsAsync();

        Assert.Equal([(0.5, "Scene 1,000 of 2,000"), (1, "Scene 2,000 of 2,000")], ran.Reports);
    }

    // The page shows the progress of one count.
    [Fact]
    public async Task ACountPressedWhileOneRunsIsThatCount()
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        var first = await host.PostAsync<SyncEnqueued>("sync/preview");
        var second = await host.PostAsync<SyncEnqueued>("sync/preview");

        Assert.Equal(new SyncEnqueued(first.JobId, SyncRefusalKind.None), second);
        Assert.Single(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ThePageCanReadHowFarARunningCountIsAndNothingOnceItEnds()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, SyncCount.ScenesInOneQuestion + 3);
        var read = new List<SyncProgress?>();
        host.Whisparr.Arriving = async sent =>
        {
            if (IsPart(sent))
            {
                var during = await ReadAsync(host);
                Assert.True(during.CountRunning);
                read.Add(during.Progress);
            }
        };

        await CountAsync(host);

        const int total = SyncCount.ScenesInOneQuestion + 3;
        Assert.Equal(
            [
                new SyncProgress(0, total, 0, SyncCount.ScenesInOneQuestion, null),
                new SyncProgress(SyncCount.ScenesInOneQuestion, total, 0, SyncCount.ScenesInOneQuestion, null),
            ],
            read);
        var ended = await ReadAsync(host);
        Assert.Equal((false, null), (ended.CountRunning, ended.Progress));
    }

    // The first part is counted by then. A user would take the count of one part for the whole.
    [Theory]
    [InlineData("cut short", "Cove could not reach Whisparr. Check that Whisparr is running.")]
    [InlineData("timed out", "Cove could not reach Whisparr. Check that Whisparr is running.")]
    [InlineData("refused", "Whisparr refused the request. The reason is in Whisparr's System → Log Files.")]
    [InlineData("no list", "Cove could not read the list of scenes. Try again.")]
    public async Task APartWhisparrDidNotAnswerFailsTheJobSayingWhyAndNoCountIsShown(string part, string why)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, SyncCount.ScenesInOneQuestion + 3);
        host.Whisparr.Answering = _ => host.Whisparr.Requests.Count(IsPart) < 2
            ? null
            : part switch
            {
                "timed out" => throw new TaskCanceledException("The request timed out."),
                "refused" => WhisparrDouble.Json(HttpStatusCode.InternalServerError, ""),
                "no list" => WhisparrDouble.Json(HttpStatusCode.OK, "{}"),
                _ => WhisparrDouble.CutShort(),
            };

        await CountAsync(host);

        host.AssertFailed("The count did not finish. " + why);
        Assert.Null((await ReadAsync(host)).View);
    }

    // Read from the client each part was sent through, because to wait it out would take minutes.
    [Fact]
    public async Task EachPartIsGivenTheLongTimeBecauseWhisparrReadsItFromItsDiskFirst()
    {
        RecordingClientFactory? clients = null;
        await using var host = await WhisparrSyncHost.StartAsync(alsoReplacing: services =>
        {
            var shipped = services.Last(service => service.ServiceType == typeof(IHttpClientFactory));
            services.AddSingleton<IHttpClientFactory>(provider => clients = new RecordingClientFactory(
                (IHttpClientFactory)shipped.ImplementationFactory!(provider)));
        });
        await AddScenesAsync(host, SyncCount.ScenesInOneQuestion + 3);
        var limits = new List<TimeSpan>();
        host.Whisparr.Arriving = sent =>
        {
            if (IsPart(sent))
            {
                limits.Add(clients!.Last!.Timeout);
            }

            return Task.CompletedTask;
        };

        await CountAsync(host);

        Assert.Equal([WhisparrTransport.LibraryReadTimeout, WhisparrTransport.LibraryReadTimeout], limits);
    }

    // A page that did not start the count has nothing else to read the failure from.
    [Fact]
    public async Task ACountThatFailsLeavesTheCountsBeforeItUntilTheNextOne()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, 1);
        await CountAsync(host);
        var first = await ReadAsync(host);
        Assert.False(first.CountFailed);

        host.Whisparr.Answering = _ => WhisparrDouble.CutShort();
        await CountAsync(host);
        var failed = await ReadAsync(host);
        Assert.Equal((first.View, true, false), (failed.View, failed.CountFailed, failed.RecountFailed));

        host.Whisparr.Answering = null;
        await CountAsync(host);
        Assert.False((await ReadAsync(host)).CountFailed);
    }

    [Fact]
    public async Task ACountThatIsStoppedIsNotAFailedOneAndNoCountIsShown()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, SyncCount.ScenesInOneQuestion + 3);
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => IsPart(sent) ? stopping.CancelAsync() : Task.CompletedTask;

        await CountAsync(host, stopping);

        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        var read = await ReadAsync(host);
        Assert.Equal((null, false), (read.View, read.CountFailed));
    }

    [Fact]
    public async Task ACountWhoseConnectionWasRemovedBeforeItRanFailsSayingSoAndShowsNoCount()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, 1);
        await host.PostAsync<SyncEnqueued>("sync/preview");
        await using (var db = host.NewContext())
        {
            await db.Set<WhisparrCredentialEntity>().ExecuteDeleteAsync(Ct);
        }

        var ran = await host.RunJobsAsync();

        const string said =
            "Nothing was compared. Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.";
        Assert.Equal(said, Assert.Single(ran.Summaries));
        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal((JobStatus.Failed, said), (job.Status, job.Error));
        Assert.Empty(host.Whisparr.Requests);
        Assert.Equal(SyncRefusalKind.NoInstanceConnected, (await ReadAsync(host)).Refusal);
        Assert.Null((await ReadAsync(host)).View);
    }

    // Held for the address it began with, the count would leave the page empty and give no reason.
    [Fact]
    public async Task ACountWhoseWhisparrWasChangedWhileItRanFailsSayingSo()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await AddScenesAsync(host, 1);
        host.Whisparr.Arriving = async sent =>
        {
            if (IsPart(sent))
            {
                await using var db = host.NewContext();
                await db.Set<WhisparrCredentialEntity>().ExecuteUpdateAsync(
                    row => row.SetProperty(one => one.Address, "http://whisparr-second:6969"), Ct);
            }
        };

        await CountAsync(host);

        host.AssertFailed(SyncCount.ConnectionChanged);
        var read = await ReadAsync(host);
        Assert.Equal((null, false, null, true), (read.View, read.CountRunning, read.Progress, read.CountFailed));
    }

    // The page shows the age of a count, and a count of a day ago says little about the library now.
    [Fact]
    public async Task ACountCarriesTheTimeItWasTakenAndIsShownForOneDay()
    {
        var clock = new MovableClock(new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero));
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        await AddScenesAsync(host, 1);
        await CountAsync(host);

        clock.Advance(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        Assert.Equal(
            new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero), (await ReadAsync(host)).View?.CountedAt);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null((await ReadAsync(host)).View);
    }

    [Fact]
    public async Task ACountThatFailsDoesNotKeepTheCountsBeforeItForLonger()
    {
        var clock = new MovableClock(new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero));
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        await AddScenesAsync(host, 1);
        await CountAsync(host);
        clock.Advance(TimeSpan.FromHours(23));
        host.Whisparr.Answering = _ => WhisparrDouble.CutShort();
        await CountAsync(host);
        Assert.NotNull((await ReadAsync(host)).View);

        clock.Advance(TimeSpan.FromHours(1));

        var read = await ReadAsync(host);
        Assert.Equal((null, true), (read.View, read.CountFailed));
    }

    [Fact]
    public void TheJobLineSeparatesThousands()
        => Assert.Equal(
            "1,200 not yet in Whisparr, 3,400 already in Whisparr (56 with no file recorded), "
                + "7 skipped with no StashDB ID.",
            SyncCount.SummaryOf(new SyncPreviewView(
                1200, 3400, 7, 56, DateTimeOffset.UnixEpoch, MetadataSource.StashDb, IdentityEndpoint.StashDb)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Id(int number)
        => number.ToString("x8", CultureInfo.InvariantCulture) + "-0000-4000-8000-000000000000";

    // Saved together, because a case fills more than one part.
    private static async Task AddScenesAsync(WhisparrSyncHost host, int count)
    {
        await using var db = host.NewContext();
        db.AddRange(Enumerable.Range(1, count).Select(number => new Video
        {
            Title = "Scene",
            RemoteIds = [new VideoRemoteId { Endpoint = LibrarySeed.StashDb, RemoteId = Id(number) }],
        }));
        await db.SaveChangesAsync(Ct);
    }

    // The last thing the job said, or nothing where it did not finish.
    private static async Task<string?> CountAsync(WhisparrSyncHost host, CancellationTokenSource? stopping = null)
    {
        Assert.NotNull((await host.PostAsync<SyncEnqueued>("sync/preview")).JobId);
        return (await host.RunJobsAsync(stopping)).Summaries.LastOrDefault();
    }

    private static Task<SyncPreviewRead> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<SyncPreviewRead>("sync/preview");

    private static bool IsPart(SentRequest sent) => sent.Is(HttpMethod.Post, "movie/list");

    private sealed class RecordingClientFactory(IHttpClientFactory shipped) : IHttpClientFactory
    {
        public HttpClient? Last { get; private set; }

        public HttpClient CreateClient(string name) => Last = shipped.CreateClient(name);
    }
}
