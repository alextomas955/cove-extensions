using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Syncing;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// The setting that adds the scene of a new video to Whisparr.
public sealed class NewVideoAddTests
{
    private const string One = "00000000-0000-4000-8000-000000000001";

    private const string Two = "00000000-0000-4000-8000-000000000002";

    private const string OneAdded = "1 scene added, 1 file linked.";

    private const string OneExcluded = "1 scene added, 1 file linked, 1 skipped (excluded).";

    private const string ThePornDb = "theporndb.net/graphql";

    // The scan passes the file while its video has no ID.
    [Fact]
    public async Task ASceneIsAddedUnmonitoredWithItsFileWhenItsVideoGetsTheId()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        var video = await AddAsync(host, "/new/one.mp4");
        await ScanAndRunAsync(host);
        Assert.Empty(host.Whisparr.Writes);

        await IdentifyAsync(host, video, One);

        Assert.Equal(OneAdded, await SaveAndRunAsync(host, video));
        var scene = Assert.Single(host.Whisparr.Scenes);
        Assert.Equal(One, Text(scene, "foreignId"));
        Assert.False(scene["monitored"]!.GetValue<bool>());
        Assert.False(scene["addOptions"]!["searchForMovie"]!.GetValue<bool>());
        Assert.Equal(WhisparrDouble.RootFolder + "/new", Text(scene, "path"));
        Assert.Equal(WhisparrDouble.RootFolder + "/new/one.mp4", Text(scene["movieFile"]!, "path"));
    }

    [Fact]
    public async Task AVideoThatHasItsIdAtTheScanIsAddedByTheScanAndOnlyOnce()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        var video = await AddAsync(host, "/new/one.mp4", One);

        Assert.Equal(OneAdded, await ScanAndRunAsync(host));

        host.Whisparr.Forget();
        await ScanAndRunAsync(host);
        await SaveAndRunAsync(host, video);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task TwoVideosOfOneSceneAddItOnce()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        await AddAsync(host, "/new/one.mp4", One);
        await AddAsync(host, "/new/again.mp4", One);

        await ScanAndRunAsync(host);

        Assert.Single(host.Whisparr.Scenes);
        Assert.Single(Adds(host));
    }

    [Fact]
    public async Task ASceneThatWhisparrDoesNotHaveIsNotAddedWhereTheSettingOnlyLinks()
    {
        await using var host = await StartAsync(adds: false);
        host.Whisparr.Knows(One);
        await AddAsync(host, "/new/one.mp4", One);

        Assert.Equal(
            "0 files linked, 1 skipped (not in Whisparr).", await ScanAndRunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AFileThatCoveHadBeforeTheSettingWasTurnedOnIsNotAdded()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        var video = await AddAsync(host, "/new/one.mp4");
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.ExecuteUpdateAsync(
                file => file.SetProperty(row => row.CreatedAt, DateTime.UtcNow.AddDays(-2)), Ct);
        }

        await IdentifyAsync(host, video, One);
        await ScanAndRunAsync(host);
        await SaveAndRunAsync(host, video);

        Assert.Empty(host.Whisparr.Scenes);
    }

    // An add would take the scene off the list.
    [Fact]
    public async Task ASceneThatTheUserExcludedIsLeftOutAndStaysExcluded()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        host.Whisparr.Knows(Two);
        host.Whisparr.Excludes(One);
        await AddAsync(host, "/new/one.mp4", One);
        await AddAsync(host, "/new/two.mp4", Two);

        var said = await ScanAndRunAsync(host);

        Assert.Equal(OneExcluded, said);
        Assert.Equal(Two, Text(Assert.Single(host.Whisparr.Scenes), "foreignId"));
        Assert.Equal(One, Text(Assert.Single(host.Whisparr.Exclusions), "foreignId"));
    }

    // Whisparr's metadata does not name the first scene, so no later try gets past the refusal.
    [Fact]
    public async Task ASceneThatWhisparrRefusesIsNamedInTheLogAndDoesNotHoldUpTheNextOne()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(Two);
        var refused = await AddAsync(host, "/new/one.mp4", One);
        await AddAsync(host, "/new/two.mp4", Two);

        var said = await ScanAndRunAsync(host);

        Assert.StartsWith("1 scene added, 1 file linked, 1 refused by Whisparr.", said, StringComparison.Ordinal);
        Assert.Equal(Two, Text(Assert.Single(host.Whisparr.Scenes), "foreignId"));
        Assert.Contains(
            host.Log.Lines,
            line => line.Message.Contains(One, StringComparison.Ordinal)
                && line.Message.Contains($"video {refused}", StringComparison.Ordinal));

        host.Whisparr.Forget();
        await ScanAndRunAsync(host);
        Assert.Empty(Adds(host));
    }

    [Theory]
    [InlineData("GET exclusions", false)]
    [InlineData("GET exclusions", true)]
    [InlineData("POST movie", false)]
    [InlineData("POST movie", true)]
    public async Task ASceneThatWhisparrDidNotAnswerAboutIsAddedByTheJobAfterTheNextScan(string request, bool lost)
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        await AddAsync(host, "/new/one.mp4", One);
        host.Whisparr.Answering = sent => (sent.ToString() == request, lost) switch
        {
            (true, true) => WhisparrDouble.Lost(),
            (true, false) => WhisparrDouble.Error(),
            _ => null,
        };

        await ScanAndRunAsync(host);
        Assert.Empty(host.Whisparr.Scenes);

        host.Whisparr.Answering = null;
        Assert.Equal(OneAdded, await ScanAndRunAsync(host));
        Assert.Single(host.Whisparr.Scenes);
    }

    [Fact]
    public async Task WithoutAQualityProfileNothingChangesUntilWhisparrHasOne()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        await AddAsync(host, "/new/one.mp4", One);
        var profiles = host.Whisparr.QualityProfiles.Select(profile => profile!.DeepClone()).ToList();
        host.Whisparr.QualityProfiles.Clear();

        Assert.Equal(
            "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles. Nothing was changed. "
                + "Cove tries again after the next scan.",
            await ScanAndRunAsync(host));
        Assert.Empty(host.Whisparr.Writes);

        profiles.ForEach(host.Whisparr.QualityProfiles.Add);
        Assert.Equal(OneAdded, await ScanAndRunAsync(host));
    }

    // Whisparr would give the scene a folder of its own.
    [Fact]
    public async Task ASceneWhoseFileIsDirectlyInARootFolderIsNotAdded()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        await AddAsync(host, "/one.mp4", One);

        Assert.Equal(
            "Some files were not linked, because they are directly in a Whisparr root folder. Move the files in a root "
                + "folder into a subfolder.",
            await ScanAndRunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(false, One)]
    [InlineData(true, Two)]
    public async Task OfAVideoWithBothIdsTheOneFromWhisparrsSourceIsAdded(bool fromThePornDb, string added)
    {
        await using var host = await StartAsync();
        if (fromThePornDb)
        {
            host.Whisparr.TakesScenesFromThePornDb();
            await host.HoldSetupAsync();
        }

        host.Whisparr.Knows(One);
        host.Whisparr.Knows(Two);
        var video = await AddAsync(host, "/new/one.mp4", One);
        await IdentifyAsync(host, video, Two, ThePornDb);

        await ScanAndRunAsync(host);

        Assert.Equal(added, Text(Assert.Single(host.Whisparr.Scenes), "foreignId"));
    }

    // The job for new videos waits already when the ID changes, so none is started for the change. The job that
    // takes the file from the old scene adds nothing, and can come after this one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASceneIsAddedWhenTheIdOfItsVideoIsCorrected(bool whisparrKeepsTheFileAtFirst)
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        host.Whisparr.Knows(Two);
        var video = await AddAsync(host, "/new/one.mp4", One);
        Assert.Equal(OneAdded, await ScanAndRunAsync(host));
        await AddAsync(host, "/new/other.mp4");
        await host.EndLibraryScanAsync();
        if (whisparrKeepsTheFileAtFirst)
        {
            host.Whisparr.Answering = sent => sent.Method == HttpMethod.Delete ? WhisparrDouble.Error() : null;
        }

        await ChangeIdAsync(host, video, Two);
        await host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", video), Ct);
        var said = (await host.RunJobsAsync()).Summaries;
        if (whisparrKeepsTheFileAtFirst)
        {
            Assert.Single(host.Whisparr.Scenes);
            host.Whisparr.Answering = null;
            await ScanAndRunAsync(host);
        }
        else
        {
            Assert.Equal(OneAdded, said[0]);
        }

        Assert.Equal([One, Two], host.Whisparr.Scenes.Select(scene => Text(scene!, "foreignId")).Order());
        var file = Assert.Single(host.Whisparr.SceneFiles);
        Assert.Equal(host.Whisparr.SceneRow(Two)["id"]!.GetValue<int>(), file["movieId"]!.GetValue<int>());
    }

    // Cove reports no saved video here, so only the scan starts the job that looks at how the import ended.
    [Fact]
    public async Task AnAddedSceneWhoseImportFailsGetsItsFileAfterTheNextScan()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        host.Whisparr.Knows(Two);
        var video = await AddAsync(host, "/new/one.mp4", One);
        await ScanAndRunAsync(host);
        await ScanAndRunAsync(host);
        await ChangeIdAsync(host, video, Two);
        host.Whisparr.FailsImports = true;
        await ScanAndRunAsync(host);
        Assert.Empty(host.Whisparr.SceneFiles);

        host.Whisparr.FailsImports = false;
        await ScanAndRunAsync(host);

        var file = Assert.Single(host.Whisparr.SceneFiles);
        Assert.Equal(host.Whisparr.SceneRow(Two)["id"]!.GetValue<int>(), file["movieId"]!.GetValue<int>());
    }

    // The other job says what it did for them.
    [Fact]
    public async Task AnOlderVideoWithACorrectedIdIsLeftToItsOwnJob()
    {
        await using var host = await StartAsync();
        host.Whisparr.Knows(One);
        host.Whisparr.Holds(host.Whisparr.Knows(Two));
        var older = await AddAsync(host, "/new/one.mp4", One);
        await ScanAndRunAsync(host);
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            LinkAfterScan = LinkAfterScanMark.TurnedOnAt(DateTimeOffset.UtcNow) with { AddsMissing = true },
        });
        await AddAsync(host, "/new/other.mp4");
        await host.EndLibraryScanAsync();
        await ChangeIdAsync(host, older, Two);
        await host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", older), Ct);

        var said = (await host.RunJobsAsync()).Summaries;

        Assert.Equal(
            [
                "Nothing to sync yet. No new video has a StashDB ID.",
                "1 file linked.",
            ],
            said);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunStopsAddingWhenTheSettingIsChangedDuringIt(bool toLinkOnly)
    {
        await using var host = await StartAsync();
        var page = new LinkingSizes().AddedFilesInOnePage;
        for (var number = 0; number <= page; number++)
        {
            var remoteId = $"00000000-0000-4000-8000-{number:D12}";
            host.Whisparr.Knows(remoteId);
            await AddAsync(host, $"/new/{number}.mp4", remoteId);
        }

        var isChanged = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (isChanged || !sent.Is(HttpMethod.Post, "movie"))
            {
                return;
            }

            isChanged = true;
            var stored = await host.StoredOptionsAsync();
            await host.StoreOptionsAsync(stored with
            {
                LinkAfterScan = toLinkOnly ? stored.LinkAfterScan! with { AddsMissing = false } : null,
            });
        };

        await ScanAndRunAsync(host);

        Assert.True(isChanged);
        Assert.InRange(host.Whisparr.Scenes.Count, 1, page);
    }

    // Cove's log page keeps only the newest lines.
    [Fact]
    public async Task ARunNamesOnlyTheFirstScenesThatWhisparrRefuses()
    {
        await using var host = await StartAsync();
        for (var number = 0; number < SyncLibraryWalk.MaxScenesNamed + 2; number++)
        {
            await AddAsync(host, $"/new/{number}.mp4", $"00000000-0000-4000-8000-{number:D12}");
        }

        var said = await ScanAndRunAsync(host);

        Assert.StartsWith("0 files linked, 102 refused by Whisparr.", said, StringComparison.Ordinal);
        Assert.Equal(
            SyncLibraryWalk.MaxScenesNamed,
            host.Log.Lines.Count(line => line.Message.Contains("because Whisparr refused it", StringComparison.Ordinal)));
        Assert.Single(
            host.Log.Lines, line => line.Message.Contains("without naming them", StringComparison.Ordinal));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string? Text(JsonNode node, string name) => node[name]?.GetValue<string>();

    private static IEnumerable<SentRequest> Adds(WhisparrSyncHost host)
        => host.Whisparr.Writes.Where(sent => sent.Is(HttpMethod.Post, "movie"));

    private static async Task<WhisparrSyncHost> StartAsync(bool adds = true)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(new WaitingClock());
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            LinkAfterScan = LinkAfterScanMark.TurnedOnAt(DateTimeOffset.UtcNow.AddDays(-1)) with { AddsMissing = adds },
        });
        await host.HoldSetupAsync();
        return host;
    }

    private static async Task<int> AddAsync(WhisparrSyncHost host, string below, string? remoteId = null)
    {
        var video = await host.Library.SceneAsync(remoteId);
        await host.AddFileAsync(host.LibraryFolder + below, video);
        return video;
    }

    private static async Task IdentifyAsync(
        WhisparrSyncHost host, int video, string remoteId, string endpoint = LibrarySeed.StashDb)
    {
        await using var db = host.NewContext();
        db.Add(new VideoRemoteId { VideoId = video, Endpoint = endpoint, RemoteId = remoteId });
        await db.SaveChangesAsync(Ct);
    }

    private static async Task ChangeIdAsync(WhisparrSyncHost host, int video, string remoteId)
    {
        await using (var db = host.NewContext())
        {
            await db.Set<VideoRemoteId>().Where(row => row.VideoId == video).ExecuteDeleteAsync(Ct);
        }

        await IdentifyAsync(host, video, remoteId);
    }

    private static async Task<string> ScanAndRunAsync(WhisparrSyncHost host)
    {
        await host.EndLibraryScanAsync();
        return await RunAsync(host);
    }

    private static async Task<string> SaveAndRunAsync(WhisparrSyncHost host, int video)
    {
        await host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", video), Ct);
        return await RunAsync(host);
    }

    // Empty where no job was started.
    private static async Task<string> RunAsync(WhisparrSyncHost host)
        => (await host.RunJobsAsync()).Summaries is { Count: > 0 } said ? said[^1] : string.Empty;
}
