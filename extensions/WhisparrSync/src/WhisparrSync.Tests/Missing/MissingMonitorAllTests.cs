using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingMonitorAllTests
{
    private const string MonitorAll = "missing/monitor-all";

    private const string StashDb = "https://stashdb.org/graphql";

    // Two pages and a bit at the page size the surface reads in.
    private const int Catalogue = 85;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The instance's own list is what a run walks now, so the host is given the same scenes the
    // paged source stands for.
    private static async Task<MonitorHost> HostOverAsync(StubProviderCatalogue catalogue)
    {
        var host = await HostWithProviderAsync(catalogue);
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
        [
            .. CatalogueSceneIds().Select(
                id => new WhisparrCatalogueScene(
                    id, id, null, null, null, null, [], [], Monitored: false, HasFile: false, 0)),
        ];
        return host;
    }

    private static IEnumerable<string> CatalogueSceneIds()
        => Enumerable.Range(0, Catalogue).Select(at => string.Create(
            CultureInfo.InvariantCulture,
            $"{(at % 3 == 0 ? "pool" : "room")}-scene-{at}"));

    private static Task<MonitorHost> HostWithProviderAsync(StubProviderCatalogue catalogue)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = StashDb,
                ApiKey = "a-key",
                Name = "stashdb",
                MaxRequestsPerMinute = 0,
            });

        return MonitorHost.CreateAsync(catalogue: catalogue, metadataConfig: config);
    }

    private static StubProviderCatalogue PagedCatalogue() => new(catalogueSize: Catalogue);

    private static async Task<MissingBulkEnqueued> MonitorAllAsync(
        MonitorHost host, string kind, int coveId, string? query = null)
    {
        var answered = await host.Http.PostAsync(
            host.RouteFor(kind, coveId, MonitorAll) + (query is null ? string.Empty : "?" + query),
            content: null,
            TestCt);

        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingBulkEnqueued>(TestCt))!;
    }

    private static async Task<List<string>> GridScenesAsync(
        MonitorHost host, string kind, int coveId, string? query)
    {
        var drawn = new List<string>();
        var page = 1;
        while (true)
        {
            var route = string.Create(
                CultureInfo.InvariantCulture,
                $"{host.RouteFor(kind, coveId, "missing")}?page={page}");
            var answered = await host.Http.GetAsync(
                query is null ? route : route + "&" + query, TestCt);
            answered.EnsureSuccessStatusCode();
            var view = (await answered.Content.ReadFromJsonAsync<MissingPageView>(TestCt))!;

            drawn.AddRange(view.Cards.Select(card => card.ProviderSceneId));
            if (drawn.Count >= view.CatalogueSize)
            {
                return drawn;
            }

            page++;
        }
    }

    // The tab's scenes as rows the instance itself holds, which is the set a reader presses Monitor
    // all over. A scene the id falls to zero for is one the catalogue names no row for.
    private static void HoldingRows(MonitorHost host, Func<int, int> rowIdAt)
        => host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
        [
            .. CatalogueSceneIds().Select(
                (id, at) => new WhisparrCatalogueScene(
                    id, id, null, null, null, null, [], [], Monitored: false, HasFile: false,
                    rowIdAt(at))),
        ];

    private static List<ActingCall> FlipsIn(MonitorHost host)
        => [.. host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.SetSceneMonitoredAsync))];

    private static void AnsweringThePageReads(MonitorHost host)
    {
        host.Client.Answering(
            nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "{}"));
    }

    private static async Task<List<string>> RunAndReadOfferedAsync(MonitorHost host)
    {
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        return [.. host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync))
            .Select(call => call.ForeignId!)];
    }

    [Fact]
    public async Task TheRouteAnswersAJobIdWithoutWaitingForTheRun()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var enqueued = await MonitorAllAsync(host, "studio", studioId);

        Assert.NotNull(enqueued.JobId);
        Assert.Equal(MissingRefusalKind.None, enqueued.Refusal);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task TheEnqueuedTypeCarriesTheExtensionsOwnPrefixAndIsExclusive()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);

        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.StartsWith("ext:" + host.ExtensionId + ":", job.Type, StringComparison.Ordinal);
        Assert.EndsWith(MissingMonitorAllJob.JobId, job.Type, StringComparison.Ordinal);
        Assert.True(job.Exclusive);
    }

    [Fact]
    public async Task TheRunIsNamedForItsEntityInCovesJobList()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);

        Assert.Equal(
            "[Whisparr Sync] Monitor every listed scene, Studio 1",
            Assert.Single(host.Jobs.Enqueued).Description);
    }

    [Fact]
    public async Task APerformerIsOfferedTheRunAsWell()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        var enqueued = await MonitorAllAsync(host, "performer", performerId);

        Assert.NotNull(enqueued.JobId);
        Assert.Single(host.Jobs.Enqueued);
    }

    // The run reads the studio as System, so the route is the last place the caller's reach is known.
    [Fact]
    public async Task AStudioTheCallerCannotReadIsRefusedAndNothingIsEnqueued()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        host.Authz.Denying(EntityKinds.Studio, studioId);

        var answered = await host.Http.PostAsync(
            host.RouteFor("studio", studioId, MonitorAll), content: null, TestCt);

        Assert.Equal(HttpStatusCode.Forbidden, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Fact]
    public async Task ATagIsRefusedAndNothingIsEnqueued()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        var tagId = await host.SeedTagAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var answered = await host.Http.PostAsync(
            host.RouteFor("tag", tagId, MonitorAll), content: null, TestCt);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Jobs.Enqueued);
        Assert.Empty(host.Client.Acting);
    }

    [Fact]
    public async Task TheRunOffersTheScenesTheGridDrawsForTheSameNarrowing()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var drawn = await GridScenesAsync(host, "studio", studioId, "q=pool");
        await MonitorAllAsync(host, "studio", studioId, "q=pool");
        var offered = await RunAndReadOfferedAsync(host);

        Assert.Equal(drawn, offered);

        // The narrowing has to leave a strict subset, or a run over everything would pass this.
        Assert.NotEmpty(drawn);
        Assert.True(drawn.Count < Catalogue, "the search narrowed nothing");
    }

    // A blank narrowing is no narrowing: a run carrying it would mark only the scenes whose title
    // holds the blank.
    [Theory]
    [InlineData(null)]
    [InlineData("q=%20%20&filters=%20")]
    public async Task AnUnnarrowedRunReachesEveryPage(string? query)
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId, query);
        var offered = await RunAndReadOfferedAsync(host);

        Assert.Equal(Catalogue, offered.Count);
        Assert.Equal(Catalogue, offered.Distinct(StringComparer.Ordinal).Count());
    }

    // The source's catalogue size qualifies a page a reader looks at. A run draws no page, so it
    // spends none of the source's request allowance on one.
    [Fact]
    public async Task TheRunAsksTheSourceForNoCatalogueSize()
    {
        var catalogue = PagedCatalogue();
        await using var host = await HostOverAsync(catalogue);
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);
        var offered = await RunAndReadOfferedAsync(host);

        Assert.Equal(Catalogue, offered.Count);
        Assert.Equal(0, catalogue.SizeReads);
    }

    [Fact]
    public async Task TheRunIssuesTheSceneAddAndNoOtherVerb()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);
        host.Client.Verbs.Clear();
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        // The catalogue read is the run's own source of scenes, the source read names the identifier
        // it is read by, the exclusion reduction keeps a scene the instance excludes out of the offer,
        // and the two defaults reads compose the add. Nothing else reaches the instance, and in
        // particular no search.
        Assert.Equal(
            [
                nameof(IWhisparrClient.AddSceneAsync),
                nameof(IWhisparrClient.ReadEntityCatalogueAsync),
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadQualityProfilesAsync),
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                nameof(IWhisparrClient.ReduceExclusionsAsync),
            ],
            host.Client.Verbs.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheRunFlipsTheRowTheInstanceHoldsAndRegistersNothing()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);
        var offered = await RunAndReadOfferedAsync(host);

        Assert.Equal(Catalogue, FlipsIn(host).Count);
        Assert.All(FlipsIn(host), call => Assert.True(call.Monitored));
        Assert.Empty(offered);
    }

    [Fact]
    public async Task AnUnmonitorAllRunFlipsEveryMonitoredRowOffAndRegistersNothing()
    {
        var progress = new RecordingJobProgress();
        await using var host = await HostOverAsync(PagedCatalogue());
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
        [
            .. CatalogueSceneIds().Select(
                (id, at) => new WhisparrCatalogueScene(
                    id, id, null, null, null, null, [], [], Monitored: at != 0, HasFile: false,
                    900 + at)),
        ];
        AnsweringThePageReads(host);
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        (await host.Http.PostAsync(
                host.RouteFor("studio", studioId, "missing/unmonitor-all"), content: null, TestCt))
            .EnsureSuccessStatusCode();
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(Catalogue - 1, FlipsIn(host).Count);
        Assert.All(FlipsIn(host), call => Assert.False(call.Monitored));
        Assert.DoesNotContain(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));
        Assert.Equal(
            "84 scenes unmonitored, 1 already unmonitored.",
            Assert.Single(progress.Summaries));
    }

    // Whisparr applies a studio's flag only to scenes it adds from then on, so monitoring a studio it
    // already lists scenes for leaves every one of them unmonitored unless each is marked.
    [Fact]
    public async Task MonitoringATrackedStudioForAllScenesFlipsEveryRowItAlreadyLists()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, """{"id":1,"monitored":true,"whisparrMonitorNewItems":false}"""),
                RecordingWhisparrClient.Json(200, """{"id":1,"monitored":true,"whisparrMonitorNewItems":true}"""))
            .Answering(nameof(IWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"))
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorRawAsync(studioId, """{"scope":"allScenes"}""");
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.True(view.Monitored);
        Assert.Equal(Catalogue, FlipsIn(host).Count);
        Assert.All(FlipsIn(host), call => Assert.True(call.Monitored));
        Assert.EndsWith(
            $" {Catalogue} scenes monitored.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    // A run that marks the listed scenes can stop part way, and a studio may have been monitored for
    // its new releases only. Either way the studio is already monitored when the reader asks for all
    // scenes, and the page and the selection bar ask through different routes.
    [Theory]
    [InlineData(false, MonitorHost.AddedStudioAtAllScenes)]
    [InlineData(false, MonitorHost.AddedStudio)]
    [InlineData(true, MonitorHost.AddedStudioAtAllScenes)]
    [InlineData(true, MonitorHost.AddedStudio)]
    public async Task AskingForAllScenesOfAMonitoredStudioFlipsEveryRowItAlreadyLists(
        bool fromASelection, string held)
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, held),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes))
            .Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        if (fromASelection)
        {
            await host.PostBulkAsync(
                $$"""{"entityType":"studios","verb":"monitor","scope":"allScenes","entityIds":[{{studioId}}]}""");
        }
        else
        {
            Assert.True((await host.ChangeScopeAsync("studio", studioId, "allScenes")).Monitored);
        }

        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(Catalogue, FlipsIn(host).Count);
        Assert.All(FlipsIn(host), call => Assert.True(call.Monitored));
    }

    // The second studio lists no scene, so nothing is said about its scenes.
    [Theory]
    [InlineData(true, " No scenes were monitored. 85 scenes already monitored.")]
    [InlineData(false, "")]
    public async Task ASelectionWithNoSceneLeftToMonitorDoesNotDenyWhatItMonitored(
        bool withListedScenes, string scenes)
    {
        const string emptyStudio = "b1c2d3e4-f5a6-4708-9192-a3b4c5d6e7f8";
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
        [
            .. host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue]
                .Select(scene => scene with { Monitored = true }),
        ];
        host.Client.EntityCatalogues[emptyStudio] = [];
        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes));
        List<int> selected = [await host.SeedStudioAsync(MonitorHost.StoredEndpoint, emptyStudio)];
        if (withListedScenes)
        {
            selected.Add(await host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue));
        }

        await host.PostBulkAsync(
            $$"""{"entityType":"studios","verb":"monitor","scope":"allScenes","entityIds":[{{string.Join(',', selected)}}]}""");
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        var studios = withListedScenes ? "2 studios" : "1 studio";
        Assert.Equal(
            $"Nothing was monitored. {studios} already monitored. 0 imported by Whisparr.{scenes}",
            Assert.Single(progress.Summaries));
    }

    // The linking reads the studio's list last, so a stop there comes before the first scene is marked.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AJobCancelledBetweenTheLinkingAndTheMarkingSaysThatItStopped(bool fromASelection)
    {
        await using var host = await HostOverAMonitoredStudioAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        await host.Options.SaveAsync(
            await host.Options.LoadAsync(TestCt)
                with
            { PerformersInWhisparr = PerformersInWhisparr.InEveryScene },
            TestCt);
        using var stopping = new CancellationTokenSource();

        if (fromASelection)
        {
            await host.PostBulkAsync(AllScenesOf(studioId));
        }
        else
        {
            await host.ChangeScopeAsync("studio", studioId, "allScenes");
        }

        host.Client.OnEntityCatalogueRead = stopping.Cancel;
        var progress = new RecordingJobProgress();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(progress, stopping.Token));

        Assert.Empty(FlipsIn(host));
        Assert.EndsWith(
            "0 imported by Whisparr. No scenes were monitored. The job was cancelled.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    // Every selected studio has its own unit closed by then, so the host already holds a line that
    // counts them. Without a summary from the run, that line is what the reader sees of the stop.
    [Fact]
    public async Task ASelectionCancelledWhileAStudiosScenesAreReadSaysThatItStopped()
    {
        await using var host = await HostOverAMonitoredStudioAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        using var stopping = new CancellationTokenSource();
        host.Client.OnEntityCatalogueRead = () =>
        {
            // Linking reads the list too. Only the marking reads the quality profiles.
            if (host.Client.Verbs.Contains(nameof(IWhisparrClient.ReadQualityProfilesAsync)))
            {
                stopping.Cancel();
                stopping.Token.ThrowIfCancellationRequested();
            }
        };
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(AllScenesOf(studioId));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(progress, stopping.Token));

        Assert.EndsWith(
            " No scenes were monitored. The job was cancelled.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASelectionWhoseConnectionMovesWhileAStudiosScenesAreReadSaysWhyNothingMoreWasSent()
    {
        await using var host = await HostOverAMonitoredStudioAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        host.Client.OnEntityCatalogueRead = () => host.SaveAnotherAddress("http://after-the-save:6969");
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(AllScenesOf(studioId));
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Empty(FlipsIn(host));
        var summary = Assert.Single(progress.Summaries);
        Assert.StartsWith("Nothing was monitored. 1 studio already monitored.", summary, StringComparison.Ordinal);
        Assert.EndsWith(" " + ConnectionChangedException.Reason, summary, StringComparison.Ordinal);
        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome));
    }

    private static string AllScenesOf(int studioId)
        => $$"""{"entityType":"studios","verb":"monitor","scope":"allScenes","entityIds":[{{studioId}}]}""";

    // The studio is monitored for all scenes already, and none of the scenes it lists are.
    private static async Task<MonitorHost> HostOverAMonitoredStudioAsync()
    {
        var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes));
        return host;
    }

    // The studio whose list was not read still needs Monitor all scenes again, in whichever order the
    // selection holds the two.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASelectionSaysThatOneStudiosScenesCouldNotBeRead(bool unreadFirst)
    {
        const string unreadStudio = "b1c2d3e4-f5a6-4708-9192-a3b4c5d6e7f8";
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client.CataloguesTooLarge.Add(unreadStudio);
        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes))
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var read = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var unread = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, unreadStudio);
        int[] selected = unreadFirst ? [unread, read] : [read, unread];

        await host.PostBulkAsync(
            $$"""{"entityType":"studios","verb":"monitor","scope":"allScenes","entityIds":[{{string.Join(',', selected)}}]}""");
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.EndsWith(
            $" {Catalogue} scenes monitored. Some scene lists could not be read.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome));
    }

    // The scenes of each studio were not added for a different reason, so one reason would be false for
    // the other studio.
    [Fact]
    public async Task ASelectionWhoseStudiosFailedForDifferentReasonsGivesNoneOfThem()
    {
        const string otherStudio = "b1c2d3e4-f5a6-4708-9192-a3b4c5d6e7f8";
        await using var host = await HostOverAsync(PagedCatalogue());
        AnsweringThePageReads(host);
        host.Client.EntityCatalogues[MonitorHost.StudioRemoteIdValue] =
            [RecordingWhisparrClient.CatalogueScene("023bacff-8d1d-4f27-bac5-bdaf833f5616")];
        host.Client.EntityCatalogues[otherStudio] =
            [RecordingWhisparrClient.CatalogueScene("7d1e5a0c-2b44-4f1a-9c3e-5b6a7c8d9e0f")];
        host.Client
            .AnsweringCatalogueReads(false)
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes));
        var first = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var second = await host.SeedStudioAsync(MonitorHost.StoredEndpoint, otherStudio);

        await host.PostBulkAsync(
            $$"""{"entityType":"studios","verb":"monitor","scope":"allScenes","entityIds":[{{first}},{{second}}]}""");
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadQualityProfilesAsync),
                RecordingWhisparrClient.Json(200, "[]"),
                RecordingWhisparrClient.Json(200, """[{"id":4,"name":"HD"}]"""))
            .Answering(nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, "[]"));
        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);

        Assert.EndsWith(
            " No scenes were monitored. 2 scenes not added to Whisparr.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingAMonitoredStudioToNewReleasesStartsNoRun()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes))
            .Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.ChangeScopeAsync("studio", studioId, "futureScenes");

        Assert.Equal(MonitorScope.FutureScenes, view.Scope);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The setup check only warns about a metadata server Cove does not have, so the reader can still
    // monitor. A scene the library holds stays as it is, as it does with the server there.
    [Fact]
    public async Task WithNoMetadataServerInCoveTheListedScenesOfAMonitoredStudioAreStillFlipped()
    {
        await using var host = await MonitorHost.CreateAsync(catalogue: PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes))
            .Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"))
            .Answering(nameof(IWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, CatalogueSceneIds().First());

        await host.ChangeScopeAsync("studio", studioId, "allScenes");
        await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);

        Assert.Equal(
            Enumerable.Range(901, Catalogue - 1), FlipsIn(host).Select(call => call.EntityId!.Value).Order());
    }

    // The run can wait behind a long job, so the setup the route checked may have changed by the
    // time it starts.
    [Fact]
    public async Task ARunWhoseSetupIsIncompleteWhenItStartsSendsNothingAndFailsSayingWhy()
    {
        var progress = new RecordingJobProgress();
        await using var host = await HostOverAsync(PagedCatalogue());
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);
        host.Client.Verbs.Clear();
        host.Setup = MonitorHost.NotReady;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Empty(host.Client.Verbs);
        Assert.Equal(
            "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook "
                + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
            Assert.Single(progress.Summaries));
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    [Fact]
    public async Task TheRunRegistersOnlyTheScenesTheCatalogueNamesNoRowFor()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => at % 2 == 0 ? 900 + at : 0);
        AnsweringThePageReads(host);
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);
        var offered = await RunAndReadOfferedAsync(host);

        // Ordered for the comparison alone. A page's order is the grid's, which the case above
        // covers, and this one is about which scene each marker carried.
        Assert.Equal(
            CatalogueSceneIds().Where((_, at) => at % 2 != 0).Order(StringComparer.Ordinal),
            offered.Order(StringComparer.Ordinal));
        Assert.Equal(
            CatalogueSceneIds().Where((_, at) => at % 2 == 0).Count(),
            FlipsIn(host).Count);
    }

    // The reader draws the tab, then Whisparr gains a row for every scene before the held copy
    // expires. An add for a scene Whisparr already holds is turned down, so a run that marked from
    // the held copy would leave every one of them unmonitored.
    [Fact]
    public async Task TheRunFlipsRowsWhisparrGainedSinceTheTabWasDrawn()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, _ => 0);
        AnsweringThePageReads(host);
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await GridScenesAsync(host, "studio", studioId, query: null);
        HoldingRows(host, at => 900 + at);
        await MonitorAllAsync(host, "studio", studioId);
        var offered = await RunAndReadOfferedAsync(host);

        Assert.Equal(Catalogue, FlipsIn(host).Count);
        Assert.Empty(offered);
    }

    // A run the instance turned down everywhere is not a completion: reported as one, a reader is
    // told their gesture landed.
    [Fact]
    public async Task ARunTheInstanceRefusedOutrightReportsTheRefusalsAndIsRecordedAsFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(409, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Equal(
            "Nothing was monitored. Whisparr refused all 85 scenes. The reason is in Whisparr's System → Log Files.",
            Assert.Single(progress.Summaries));
        Assert.Equal([85], progress.DeclaredUnitCounts);
        Assert.Equal(85, progress.Units.Count(unit => unit.Outcome == JobUnitOutcome.Failed));
    }

    // A catalogue the instance's own list could not be read for is not one with nothing missing.
    [Fact]
    public async Task ARunWhoseCatalogueCouldNotBeReadStopsAndIsRecordedAsFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await HostOverAsync(PagedCatalogue());
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadEntityCatalogueAsync));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Equal(
            "Nothing was monitored. Cove could not read the list of scenes. Try again.",
            Assert.Single(progress.Summaries));
    }

    // A page read while Whisparr was restarting holds its reading for a few seconds. A run that
    // starts inside them asks the instance, which is answering again.
    [Fact]
    public async Task ARunStartedWhileTheHeldReadingSaysWhisparrIsUnreachableAsksTheInstance()
    {
        await using var host = await HostOverAsync(PagedCatalogue());
        host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadSceneByRemoteIdAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        await MonitorAllAsync(host, "studio", studioId);

        host.Setup = MonitorHost.Unreachable;
        (await host.Http.PostAsync(host.SetupRoute + "/check", content: null, TestCt))
            .EnsureSuccessStatusCode();
        host.Setup = MonitorHost.Ready;

        var offered = await RunAndReadOfferedAsync(host);

        Assert.Equal(Catalogue, offered.Count);
    }

    // Without the exclusion list the set carries the scenes the reader excluded in Whisparr, so
    // marking it would want them again.
    [Fact]
    public async Task ARunWhosePageCouldNotSubtractTheExclusionsMarksNothing()
    {
        var progress = new RecordingJobProgress();
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client.ExclusionListDoesNotArrive = true;
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Empty(FlipsIn(host));
        Assert.Equal(
            "Nothing was monitored. Cove could not read the list of scenes. Try again.",
            Assert.Single(progress.Summaries));
    }

    // The discriminating control: one marked scene keeps the same run a completion, so the answer
    // above is about the refusals rather than about the driver.
    [Fact]
    public async Task ARunThatMarkedOneSceneIsNotRecordedAsFailed()
    {
        var progress = new RecordingJobProgress();
        await using var host = await HostOverAsync(PagedCatalogue());
        HoldingRows(host, at => 900 + at);
        AnsweringThePageReads(host);
        host.Client.Answering(
            nameof(RecordingWhisparrClient.SetSceneMonitoredAsync),
            RecordingWhisparrClient.Json(200, "{}"),
            RecordingWhisparrClient.Json(409, "{}"));
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        await MonitorAllAsync(host, "studio", studioId);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            "1 scene monitored, 84 refused by Whisparr.",
            Assert.Single(progress.Summaries));
    }
}
