using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Every case declares two library roots and two instance roots, and the instance's first declared
// root is never the one the entity's files sit under, so a fallback to the instance's first answer
// shows up rather than passing by coincidence. Assertions read the body the instance received,
// because the add body is composed below the level a call site can see.
public sealed class EntityRootOnEveryAddTests
{
    // The library root the instance lists first, holding none of the entity's files.
    private const string FirstCoveRoot = "G:/Downloads/P";

    // The library root the entity's own files sit under.
    private const string SecondCoveRoot = "I:/Downloads/P";

    private const string FirstInstanceRoot = "/g-downloads-p/videos";

    private const string SecondInstanceRoot = "/i-downloads-p/videos";

    private const string Folder = SecondCoveRoot + "/Exploited College Girls";

    private const string RootFolderInside = SecondInstanceRoot + "/Exploited College Girls";

    // The profile the instance offers first, which is not the lowest numbered.
    private const int OfferedProfileId = 4;

    private const long SampleSize = 41;

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";
    private const string ThirdScene = "b4d1e7c0-5a62-4f19-9d3e-0c8a7f26b514";

    // The entity read answering that the instance already holds the studio.
    private const string HeldStudio =
        """{"id":9,"foreignId":"44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e","monitored":true}""";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheMonitorAddCarriesTheRootTheStudiosOwnFilesSitUnder()
    {
        await using var fixture = await StudioFixture.CreateAsync();

        await fixture.Host.MonitorAsync("studio", fixture.StudioId);

        Assert.Equal(SecondInstanceRoot, RootOn(fixture.SingleAdd("api/v5/studio")));
    }

    // The refusal names this entity's own library root, not the instance's root list. The
    // instance's list is fine here; what is unsettled is which root holds this studio's files.
    [Fact]
    public async Task AStudioWhoseRootAgreedOnNothingIsNotAdded()
    {
        await using var fixture = await StudioFixture.CreateAsync(instanceHoldsTheSample: false);

        var view = await fixture.Host.MonitorAsync("studio", fixture.StudioId);

        Assert.Equal(MonitorRefusalKind.NoAgreedRootForThisEntity, view.Refusal);
        Assert.DoesNotContain(fixture.Sent, call => call.Method == HttpMethod.Post);
    }

    // The refusal names the settings page as the remedy, and that page lists a root only once
    // something has recorded a reading for it. Without this the reader reaches a page that does not
    // list the folder.
    [Fact]
    public async Task AStudioWhoseRootAgreedOnNothingPutsThatRootOnTheSettingsPage()
    {
        await using var fixture = await StudioFixture.CreateAsync(instanceHoldsTheSample: false);

        await fixture.Host.MonitorAsync("studio", fixture.StudioId);

        var listed = Assert.Single(
            (await fixture.Host.ReadFolderMappingsAsync()).Roots,
            root => root.Root == SecondCoveRoot);
        Assert.NotNull(listed.Refusal);
    }

    [Fact]
    public async Task TheTrackAddCarriesTheRootTheStudiosOwnFilesSitUnder()
    {
        await using var fixture = await StudioFixture.CreateAsync();

        await TrackAsync(fixture);

        Assert.Equal(SecondInstanceRoot, RootOn(fixture.SingleAdd("api/v5/studio")));
    }

    [Fact]
    public async Task AStudioWhoseRootAgreedOnNothingIsNotTracked()
    {
        await using var fixture = await StudioFixture.CreateAsync(instanceHoldsTheSample: false);

        var result = await TrackAsync(fixture);

        Assert.Equal(MissingTrackOutcome.NoAgreedRootForThisEntity, result.Outcome);
        Assert.DoesNotContain(fixture.Sent, call => call.Method == HttpMethod.Post);
    }

    // A studio with no file has nothing to derive a root from, which is a different fact from a
    // root the instance would not agree to, so it is added rather than refused.
    [Fact]
    public async Task AStudioOwningNoFileIsAddedAtTheRootTheInstanceOfferedFirst()
    {
        await using var fixture = await StudioFixture.CreateAsync(seedTheFile: false);

        await fixture.Host.MonitorAsync("studio", fixture.StudioId);

        Assert.Equal(FirstInstanceRoot, RootOn(fixture.SingleAdd("api/v5/studio")));
    }

    [Fact]
    public async Task AddingEveryMissingSceneComposesWithTheStudiosRoot()
    {
        await using var fixture = await StudioFixture.CreateAsync(studioRead: HeldStudio);
        await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);

        await fixture.Host.AddAllMissingViewAsync("studio", fixture.StudioId);
        await fixture.Host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.Equal(SecondInstanceRoot, RootOn(fixture.SingleAdd(WhisparrInstance.ScenePath)));
    }

    [Fact]
    public async Task ASelectionOfMissingScenesComposesWithTheStudiosRoot()
    {
        await using var fixture = await StudioFixture.CreateAsync();

        await fixture.MarkSelectedAsync(FirstScene, SecondScene, ThirdScene);

        Assert.All(
            fixture.Adds(WhisparrInstance.ScenePath),
            body => Assert.Equal(SecondInstanceRoot, RootOn(body)));
    }

    // Counted on the library reads the composition takes, one per configured root. A per-scene
    // composition would repeat those reads for every scene on a page.
    [Fact]
    public async Task ASelectionComposesItsRootOnceForTheRun()
    {
        await using var fixture = await StudioFixture.CreateAsync();

        await fixture.MarkSelectedAsync(FirstScene, SecondScene, ThirdScene);

        Assert.Equal(3, fixture.Adds(WhisparrInstance.ScenePath).Count);
        Assert.Equal([FirstCoveRoot, SecondCoveRoot], fixture.Host.RootCounts);
    }

    [Fact]
    public async Task OneMissingSceneFromACardComposesWithTheRouteEntitysRoot()
    {
        await using var fixture = await StudioFixture.CreateAsync();

        await MonitorCardAsync(fixture);

        Assert.Equal(SecondInstanceRoot, RootOn(fixture.SingleAdd(WhisparrInstance.ScenePath)));
    }

    // The studio's other files sit under the first root, so a composition keyed on the owning
    // entity rather than on the video would send this scene to the wrong root.
    [Fact]
    public async Task OneSceneIsAddedAtTheRootItsOwnFileSitsUnder()
    {
        await using var fixture = await StudioFixture.CreateAsync(seedTheFile: false);
        await fixture.Host.SeedStudioFileAsync(
            fixture.StudioId, FirstCoveRoot + "/Exploited College Girls", SampleSize);
        var videoId = await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);
        fixture.InstanceHolds(await fixture.Host.SeedSceneFileAsync(videoId, Folder));

        await fixture.Host.SceneActionAsync(videoId, "add");

        Assert.Equal(SecondInstanceRoot, RootOn(fixture.SingleAdd(WhisparrInstance.ScenePath)));
    }

    [Fact]
    public async Task ASceneOwningNoFileIsAddedAtTheRootTheInstanceOfferedFirst()
    {
        await using var fixture = await StudioFixture.CreateAsync();
        var videoId = await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);

        await fixture.Host.SceneActionAsync(videoId, "add");

        Assert.Equal(FirstInstanceRoot, RootOn(fixture.SingleAdd(WhisparrInstance.ScenePath)));
    }

    // Nothing was sent, so a refusal saying the instance declined would name the wrong party.
    [Fact]
    public async Task ASceneWhoseRootAgreedOnNothingNamesItsOwnFolderAsTheCause()
    {
        await using var fixture = await StudioFixture.CreateAsync(instanceHoldsTheSample: false);
        var videoId = await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);
        await fixture.Host.SeedSceneFileAsync(videoId, Folder);

        var answered = await fixture.Host.SceneActionAsync(videoId, "add");

        Assert.Equal(SceneRefusalKind.NoAgreedRootForThisEntity, answered.Refusal);
        Assert.DoesNotContain(fixture.Sent, call => call.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task ASelectionAddOverASceneWhoseRootAgreedOnNothingSkipsItAndCompletes()
    {
        await using var fixture = await StudioFixture.CreateAsync(instanceHoldsTheSample: false);
        var videoId = await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);
        await fixture.Host.SeedSceneFileAsync(videoId, Folder);
        var progress = new RecordingJobProgress();

        var enqueued = await fixture.Host.PostSceneBatchAsync(
            $$"""{"entityType":"video","verb":"add","coveIds":[{{videoId}}]}""");
        enqueued.EnsureSuccessStatusCode();
        await fixture.Host.Jobs.RunLastAsync(progress, TestCt);

        Assert.Equal(
            new ReportedUnit(
                videoId.ToString(CultureInfo.InvariantCulture),
                JobUnitOutcome.Skipped,
                nameof(SceneRefusalKind.NoAgreedRootForThisEntity),
                Disposed: true),
            Assert.Single(progress.Units));
        Assert.Equal("Nothing was added. 1 scene skipped.", progress.Summaries[^1]);
        Assert.DoesNotContain(fixture.Sent, call => call.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task AMissingSceneCardWhoseRootAgreedOnNothingNamesItsOwnFolderAsTheCause()
    {
        await using var fixture = await StudioFixture.CreateAsync(instanceHoldsTheSample: false);

        var result = await MonitorCardAsync(fixture);

        Assert.Equal(MissingSceneActionRefusal.NoAgreedRootForThisEntity, result.Refusal);
        Assert.DoesNotContain(fixture.Sent, call => call.Method == HttpMethod.Post);
    }

    // The setup check passes this arrangement: the library path is /i-downloads-p/videos in Whisparr,
    // and Whisparr's root folder is a folder inside it.
    [Fact]
    public async Task AStudioWhoseFilesAreInARootFolderInsideTheLibraryPathIsAddedAtThatRootFolder()
    {
        await using var fixture = await StudioFixture.CreateAsync(
            instanceRoots: [FirstInstanceRoot, RootFolderInside]);
        await fixture.StateTheLibraryPathAsync();

        await fixture.Host.MonitorAsync("studio", fixture.StudioId);

        Assert.Equal(RootFolderInside, RootOn(fixture.SingleAdd("api/v5/studio")));
    }

    [Fact]
    public async Task ASceneWhoseFileIsInARootFolderInsideTheLibraryPathIsAddedAtThatRootFolder()
    {
        await using var fixture = await StudioFixture.CreateAsync(
            instanceRoots: [FirstInstanceRoot, RootFolderInside]);
        await fixture.StateTheLibraryPathAsync();
        var videoId = await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);
        await fixture.Host.SeedSceneFileAsync(videoId, Folder);

        await fixture.Host.SceneActionAsync(videoId, "add");

        Assert.Equal(RootFolderInside, RootOn(fixture.SingleAdd(WhisparrInstance.ScenePath)));
    }

    // A download is placed at the top of the library path when its scene has no file yet, so an entity
    // can have files that are in no root folder.
    [Fact]
    public async Task AStudioWhoseFilesAreInNoRootFolderIsAddedAtTheFirstOneInsideTheLibraryPath()
    {
        await using var fixture = await StudioFixture.CreateAsync(
            instanceRoots:
            [
                FirstInstanceRoot, SecondInstanceRoot + "/Another Studio", SecondInstanceRoot + "/A Third",
            ]);
        await fixture.StateTheLibraryPathAsync();

        await fixture.Host.MonitorAsync("studio", fixture.StudioId);

        Assert.Equal(
            SecondInstanceRoot + "/Another Studio", RootOn(fixture.SingleAdd("api/v5/studio")));
    }

    // The path is known, so telling the reader to enter it would send them to a field that is right
    // already. What is missing is a root folder in Whisparr.
    [Fact]
    public async Task AnAddInALibraryPathWithNoRootFolderInsideItOrAroundItSaysSoOnEverySurface()
    {
        await using var fixture = await StudioFixture.CreateAsync(
            instanceRoots: [FirstInstanceRoot, "/i-downloads-p/other"]);
        await fixture.StateTheLibraryPathAsync();
        var videoId = await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);
        await fixture.Host.SeedSceneFileAsync(videoId, Folder);

        var monitored = await fixture.Host.MonitorAsync("studio", fixture.StudioId);
        var tracked = await TrackAsync(fixture);
        var card = await MonitorCardAsync(fixture);
        var scene = await fixture.Host.SceneActionAsync(videoId, "add");

        Assert.Equal(MonitorRefusalKind.NoRootFolderInThisLibraryPath, monitored.Refusal);
        Assert.Equal(MissingTrackOutcome.NoRootFolderInThisLibraryPath, tracked.Outcome);
        Assert.Equal(MissingSceneActionRefusal.NoRootFolderInThisLibraryPath, card.Refusal);
        Assert.Equal(SceneRefusalKind.NoRootFolderInThisLibraryPath, scene.Refusal);
        Assert.Equal(
            Enumerable.Repeat(SecondInstanceRoot, 4),
            [monitored.LibraryPath, tracked.LibraryPath, card.LibraryPath, scene.LibraryPath]);
        Assert.DoesNotContain(fixture.Sent, call => call.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task AddMyScenesInALibraryPathWithNoRootFolderNamesThePathAndStartsNoJob()
    {
        await using var fixture = await StudioFixture.CreateAsync(
            studioRead: HeldStudio, instanceRoots: [FirstInstanceRoot]);
        await fixture.StateTheLibraryPathAsync();

        var answered = await fixture.Host.AddAllMissingViewAsync("studio", fixture.StudioId);

        Assert.Equal(
            new AddAllMissingEnqueued(
                null, MonitorRefusalKind.NoRootFolderInThisLibraryPath, SecondInstanceRoot),
            answered);
    }

    [Fact]
    public async Task AJobInALibraryPathWithNoRootFolderNamesThePath()
    {
        await using var fixture = await StudioFixture.CreateAsync(instanceRoots: [FirstInstanceRoot]);
        await fixture.StateTheLibraryPathAsync();
        var progress = new RecordingJobProgress();

        (await fixture.Host.PostRawAsync(
            "studio",
            fixture.StudioId,
            "missing/bulk-monitor",
            $$"""{"providerSceneIds":["{{FirstScene}}"],"verb":"monitor"}""")).EnsureSuccessStatusCode();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Host.RunEnqueuedBatchAsync(progress));

        Assert.Equal(
            $"Nothing was monitored. Whisparr has no root folder for {SecondInstanceRoot}. Add one in "
                + "Whisparr's Settings → Media Management.",
            progress.Summaries[^1]);
    }

    // Whisparr stores a root folder as it was typed. Where file names ignore case, that can differ
    // from the name Cove read from the disk.
    [Fact]
    public async Task ARootFolderSpelledInAnotherCaseStillHoldsTheFiles()
    {
        var typed = SecondInstanceRoot + "/exploited college girls";
        await using var fixture = await StudioFixture.CreateAsync(
            instanceRoots: [FirstInstanceRoot, SecondInstanceRoot + "/Another Studio", typed]);
        await fixture.StateTheLibraryPathAsync();
        var videoId = await fixture.Host.SeedStudioSceneAsync(
            fixture.StudioId, MonitorHost.StoredEndpoint, FirstScene);
        await fixture.Host.SeedSceneFileAsync(videoId, Folder);

        await fixture.Host.MonitorAsync("studio", fixture.StudioId);
        await fixture.Host.SceneActionAsync(videoId, "add");

        Assert.Equal(typed, RootOn(fixture.SingleAdd("api/v5/studio")));
        Assert.Equal(typed, RootOn(fixture.SingleAdd(WhisparrInstance.ScenePath)));
    }

    [Fact]
    public async Task OfTwoRootFoldersThatDifferOnlyInCaseTheOneTheLibraryPathIsAtIsNamed()
    {
        await using var fixture = await StudioFixture.CreateAsync(
            instanceRoots: ["/i-downloads-p/Videos", SecondInstanceRoot]);
        await fixture.StateTheLibraryPathAsync();

        await fixture.Host.MonitorAsync("studio", fixture.StudioId);

        Assert.Equal(SecondInstanceRoot, RootOn(fixture.SingleAdd("api/v5/studio")));
    }

    private static async Task<MissingTrackResult> TrackAsync(StudioFixture fixture)
    {
        var answered = await fixture.Host.Http.PostAsync(
            fixture.Host.RouteFor("studio", fixture.StudioId, "missing/track"),
            JsonContent.Create(new MissingEntryRequest(MissingEntryMode.TrackOnly)),
            TestCt);
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingTrackResult>(TestCt))!;
    }

    private static async Task<MissingSceneActionResult> MonitorCardAsync(StudioFixture fixture)
    {
        var answered = await fixture.Host.Http.PostAsync(
            fixture.Host.RouteFor("studio", fixture.StudioId, "missing/" + FirstScene + "/monitor"),
            content: null,
            TestCt);
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<MissingSceneActionResult>(TestCt))!;
    }

    private static string RootOn(string body)
        => Assert.IsType<JsonObject>(JsonNode.Parse(body))["rootFolderPath"]!.GetValue<string>();

    private sealed class StudioFixture : IAsyncDisposable
    {
        private readonly BodyRecordingHandler _bytes;
        private readonly string[] _listing;

        private StudioFixture(
            MonitorHost host, BodyRecordingHandler bytes, string[] listing, int studioId)
        {
            Host = host;
            _bytes = bytes;
            _listing = listing;
            StudioId = studioId;
        }

        // The probe's listing is composed from a path the library really seeded, so the instance is
        // asked about the path the product asked about rather than one this case guessed at.
        public void InstanceHolds(string covePath)
            => _listing[0] = ListingHolding(
                covePath.Replace(SecondCoveRoot, SecondInstanceRoot, StringComparison.Ordinal));

        public MonitorHost Host { get; }

        public int StudioId { get; }

        public IReadOnlyList<(HttpMethod Method, string Path, string Body)> Sent => _bytes.Requests;

        public static async Task<StudioFixture> CreateAsync(
            bool seedTheFile = true,
            bool instanceHoldsTheSample = true,
            string? studioRead = null,
            string[]? instanceRoots = null)
        {
            var rootFolders = JsonSerializer.Serialize(
                (instanceRoots ?? [FirstInstanceRoot, SecondInstanceRoot])
                .Select((path, index) => new { id = index + 1, path, accessible = true }));
            var listing = new[]
            {
                $$"""{"parent":"{{SecondInstanceRoot}}/","directories":[],"files":[]}""",
            };

            var bytes = BodyRecordingHandler.AnsweringEach((method, path) =>
            {
                if (path.EndsWith("/qualityprofile", StringComparison.Ordinal))
                {
                    return (HttpStatusCode.OK,
                        $$"""[{"id":{{OfferedProfileId}},"name":"Any"},{"id":1,"name":"HD-1080p"}]""");
                }

                if (path.EndsWith("/rootfolder", StringComparison.Ordinal))
                {
                    return (HttpStatusCode.OK, rootFolders);
                }

                if (path.EndsWith("/filesystem", StringComparison.Ordinal))
                {
                    return (HttpStatusCode.OK, listing[0]);
                }

                // The entity read's status is what says whether the instance holds the studio, so a
                // read answering a success would describe an instance holding every entity asked
                // about and the monitor path would never compose an add.
                if (method == HttpMethod.Get
                    && path.Contains("/studio/", StringComparison.Ordinal))
                {
                    return studioRead is null
                        ? (HttpStatusCode.NotFound, string.Empty)
                        : (HttpStatusCode.OK, studioRead);
                }

                return (HttpStatusCode.OK, "[]");
            });

            var host = await MonitorHost.CreateAsync(
                bytes: bytes,
                libraryConfig: new CoveConfiguration
                {
                    CovePaths =
                    [
                        new CovePath { Path = FirstCoveRoot },
                        new CovePath { Path = SecondCoveRoot },
                    ],
                });

            var studioId = await host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

            var fixture = new StudioFixture(host, bytes, listing, studioId);

            if (seedTheFile)
            {
                var seeded = await host.SeedStudioFileAsync(studioId, Folder, SampleSize);
                if (instanceHoldsTheSample)
                {
                    fixture.InstanceHolds(seeded);
                }
            }

            return fixture;
        }

        public async Task StateTheLibraryPathAsync()
        {
            var saved = await Host.SaveFolderMappingAsync(SecondCoveRoot, SecondInstanceRoot);
            Assert.Null(saved.Refusal);
        }

        public async Task MarkSelectedAsync(params string[] providerSceneIds)
        {
            var ticked = string.Join(",", providerSceneIds.Select(id => $"\"{id}\""));
            using var content = new StringContent(
                $$"""{"providerSceneIds":[{{ticked}}]}""", Encoding.UTF8, "application/json");
            var enqueued = await Host.Http.PostAsync(
                Host.RouteFor("studio", StudioId, "missing/bulk-monitor"), content, TestCt);
            enqueued.EnsureSuccessStatusCode();

            await Host.RunEnqueuedBatchAsync(new RecordingJobProgress());
        }

        public IReadOnlyList<string> Adds(string path)
            => [.. _bytes.Requests
                .Where(sent => sent.Method == HttpMethod.Post
                    && sent.Path.EndsWith(path, StringComparison.Ordinal))
                .Select(sent => sent.Body)];

        public string SingleAdd(string path) => Assert.Single(Adds(path));

        private static string ListingHolding(string instancePath)
            => $$"""
                {"parent":"{{SecondInstanceRoot}}/","directories":[],
                 "files":[{"path":"{{instancePath}}","size":{{SampleSize}}}]}
                """;

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }
}
