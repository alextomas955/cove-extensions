using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Adding;

// Whisparr refuses a folder that is not exactly one of its own, and a library folder need not be
// one: a root folder can be inside it, or hold it.
public sealed class AddRootFolderTests
{
    // The library folder is /mnt/data in Whisparr. Whisparr lists another root folder first, so an add
    // that takes the first one shows. Of two that hold the same number of files, the first is taken.
    [Theory]
    [InlineData("/mnt/data/scenes", "/mnt/data/scenes")]
    [InlineData("/mnt/data/scenes|/mnt/data/clips", "/mnt/data/clips")]
    [InlineData("/mnt/data|/mnt/data/clips", "/mnt/data/clips")]
    [InlineData("/mnt/data/clips|/mnt/data/clips/new", "/mnt/data/clips/new")]
    [InlineData("/mnt/data", "/mnt/data")]
    [InlineData("/mnt", "/mnt")]
    [InlineData("/mnt/Data|/mnt/data", "/mnt/data")]
    [InlineData("/mnt/data/films|/mnt/data/series", "/mnt/data/films")]
    [InlineData("/mnt/data/films|/mnt/data/CLIPS", "/mnt/data/CLIPS")]
    [InlineData("/mnt/data/Clips|/mnt/data/scenes|/mnt/data/clips", "/mnt/data/clips")]
    [InlineData("/mnt/data-old", null)]
    public async Task TheAddNamesTheRootFolderThatHoldsMostOfTheFiles(string rootFolders, string? expected)
    {
        await using var host = await StartAsync(
            "scenes/1", "scenes/2", "scenes/3", "clips/4", "clips/new/5", "clips/new/6", "clips/new/7",
            "clips/new/8", "Clips/9", "Clips/10");
        HoldsRootFolders(host, rootFolders.Split('|'));

        var view = await host.PressEntityAsync("monitor");

        Assert.Equal(expected is null ? (string?[])[] : [expected], RootFoldersNamed(host));
        Assert.Equal(
            expected is null
                ? new Refusal(RefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: "/mnt/data")
                : RefusalKind.None,
            view.Refusal);
    }

    // A folder is found in another case than its files are stored in. The database's own upper() leaves
    // an accented letter as it is, so a name folded outside the database matches nothing.
    [Fact]
    public async Task ARootFolderInAnotherCaseIsFoundWhereItsNameHasAnAccent()
    {
        await using var host = await StartAsync("Vid\u00e9os/1");
        HoldsRootFolders(host, "/mnt/data/films", "/mnt/data/vid\u00e9os");

        await host.PressEntityAsync("monitor");

        Assert.Equal(["/mnt/data/vid\u00e9os"], RootFoldersNamed(host));
    }

    // No share of the files is too small to decide. The files of another studio or performer do not
    // count, and neither do those in a folder whose name only starts as a library folder's does.
    [Theory]
    [InlineData("studio", 1, 2, "/mnt/two")]
    [InlineData("performer", 1, 2, "/mnt/two")]
    [InlineData("studio", 0, 1, "/mnt/two")]
    [InlineData("studio", 2, 1, "/mnt/one")]
    [InlineData("studio", 2, 2, "/mnt/one")]
    public async Task OfTwoLibraryFoldersTheOneWithMoreFilesDecidesAndTheFirstOneOnATie(
        string kind, int inOne, int inTwo, string expected)
    {
        await using var host = await StartAsync();
        var one = host.AddLibraryFolder("/mnt/one");
        var two = host.AddLibraryFolder("/mnt/two");
        HoldsRootFolders(host, "/mnt/one", "/mnt/two");
        for (var number = 0; number < inOne + inTwo; number++)
        {
            await host.AddFileAsync($"{(number < inOne ? one : two)}/{number}/scene.mp4", videoId: 1);
        }

        var other = kind == "studio"
            ? await host.Library.SceneAsync(null, await host.Library.StudioAsync(), performerId: 1)
            : await host.Library.SceneAsync(null, studioId: 1, await host.Library.PerformerAsync());
        for (var number = 0; number < 4; number++)
        {
            await host.AddFileAsync($"{one}/other/{number}.mp4", other);
            await host.AddFileAsync($"{two}/other/two {number}.mp4", other);
            await host.Library.FileAsync($"{one}-old/{number}.mp4", videoId: 1);
        }

        await host.AddFileAsync(one + "/other/4.mp4", other);
        await host.HoldSetupAsync();
        await host.PressEntityAsync("monitor", new { scope = "allScenes" }, kind);

        Assert.Equal([expected], RootFoldersNamed(host));
    }

    // Windows takes a library path in any case. The files keep the case they were found in.
    [Fact]
    public async Task ALibraryPathInAnotherCaseThanItsFilesStillDecidesTheRootFolder()
    {
        await using var host = await StartAsync();
        var folder = host.AddLibraryFolder("/mnt/two");
        HoldsRootFolders(host, "/mnt/two");
        await host.AddFileAsync(folder + "/1/scene.mp4", videoId: 1);
        host.SpellInCapitals(folder);
        await host.HoldSetupAsync();

        await host.PressEntityAsync("monitor");

        Assert.Equal(["/mnt/two"], RootFoldersNamed(host));
    }

    [Fact]
    public async Task OfTwoLibraryPathsThatDifferOnlyInCaseEachHasItsOwnFiles()
    {
        await using var host = await StartAsync();
        var one = host.AddLibraryFolder("/mnt/one");
        var two = host.AddCapitalsOf(one, "/mnt/two");
        HoldsRootFolders(host, "/mnt/one", "/mnt/two/clips", "/mnt/two/films");
        foreach (var file in new[]
        {
            one + "/clips/1.mp4", one + "/clips/2.mp4", two + "/clips/3.mp4", two + "/films/4.mp4", two + "/films/5.mp4",
        })
        {
            await host.AddFileAsync(file, videoId: 1);
        }

        await host.PutAsync<JsonObject>(
            "addressing/folder-mappings", new { coveRoot = two, instancePath = "/mnt/two" });
        await host.HoldSetupAsync();

        await host.PressEntityAsync("monitor");

        Assert.Equal(["/mnt/two/films"], RootFoldersNamed(host));
    }

    // The studio's other files are in another library folder.
    [Fact]
    public async Task ASceneIsAddedAtTheRootFolderOfItsOwnFile()
    {
        await using var host = await StartAsync("1", "2");
        HoldsRootFolders(host, "/mnt/data");
        var scene = await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1);
        await host.AddFileAsync(host.LibraryFolder + "/own/scene.mp4", scene);

        await host.PostAsync<SceneActionResult>($"scene/{scene}/add");

        Assert.Equal([WhisparrDouble.RootFolder], RootFoldersNamed(host));
    }

    // A download for a scene with no file is placed at the top of the library folder, so a studio can
    // have files that are in no root folder.
    [Theory]
    [InlineData(true, true, "/mnt/data/films")]
    [InlineData(false, true, "/mnt/data/series")]
    [InlineData(false, false, "/mnt/data/films")]
    public async Task WhereNoRootFolderHoldsAFileTheFirstAvailableOneInsideTheLibraryFolderIsNamedAndTheFirstWhereNoneIs(
        bool filmsAvailable, bool seriesAvailable, string expected)
    {
        await using var host = await StartAsync("1", "2");
        host.Whisparr.HoldsRootFolder("/mnt/data/films", filmsAvailable);
        host.Whisparr.HoldsRootFolder("/mnt/data/series", seriesAvailable);

        await host.PressEntityAsync("monitor");

        Assert.Equal([expected], RootFoldersNamed(host));
    }

    [Theory]
    [InlineData("films/new/scene", "/mnt/data/films|/mnt/data/series", "/mnt/data/films")]
    [InlineData("series/new/scene", "/mnt/data/films|/mnt/data/series", "/mnt/data/series")]
    [InlineData("films/new/scene", "/mnt/data|/mnt/data/films", "/mnt/data/films")]
    [InlineData("new/scene", "/mnt/data/films|/mnt/data/series|/mnt/data", "/mnt/data")]
    public async Task ASyncAddsASceneAtTheRootFolderAndTheFolderItsFileIsIn(
        string file, string rootFolders, string expected)
    {
        await using var host = await StartAsync(file);
        HoldsRootFolders(host, rootFolders.Split('|'));
        host.Whisparr.Knows(ExampleLibrary.OwnedScene);

        await host.SyncLibraryAsync();

        Assert.Equal([expected], RootFoldersNamed(host));
        Assert.Equal(
            "/mnt/data/" + file[..file.LastIndexOf('/')],
            Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "movie")).Json!["path"]!
                .GetValue<string>());
    }

    // Whisparr takes a scene's folder only in one of its root folders.
    [Fact]
    public async Task ASyncDoesNotAddASceneWhoseFileIsBesideTheRootFolders()
    {
        await using var host = await StartAsync("new/scene");
        HoldsRootFolders(host, "/mnt/data/films", "/mnt/data/series");
        host.Whisparr.Knows(ExampleLibrary.OwnedScene);

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Empty(RootFoldersNamed(host));
        Assert.Equal(
            "Nothing was added. 1 scene not added to Whisparr. Whisparr has no root folder for /mnt/data. Add one "
                + "in Whisparr's Settings → Media Management.",
            said);
    }

    // Whisparr calls an empty mount point available. Cove finds no download there, nor in a folder that is
    // none of its library paths.
    [Theory]
    [InlineData("away")]
    [InlineData("empty")]
    [InlineData("not in Cove")]
    public async Task AStudioWithNoFileIsAddedAtTheFirstRootFolderThatCoveReaches(string first)
    {
        await using var host = await StartAsync();
        if (first != "not in Cove")
        {
            var library = host.AddLibraryFolder("/mnt/usb");
            if (first == "away")
            {
                File.Delete(await host.AddFileAsync(library + "/1/scene.mp4"));
            }
        }

        var listedFirst = host.Whisparr.HoldsRootFolder("/mnt/usb");
        host.Whisparr.RootFolders.Remove(listedFirst);
        host.Whisparr.RootFolders.Insert(0, listedFirst);
        await host.HoldSetupAsync();

        await host.PressEntityAsync("monitor");

        Assert.Equal([WhisparrDouble.RootFolder], RootFoldersNamed(host));
    }

    // The first download is what shows Cove where the folder is.
    [Fact]
    public async Task WithAnEmptyLibraryAStudioIsAddedAtTheFirstRootFolder()
    {
        await using var host = await StartAsync();
        host.Configuration.CovePaths.Clear();
        host.AddLibraryFolder("/mnt/new");
        host.Whisparr.RootFolders.Clear();
        HoldsRootFolders(host, "/mnt/new");
        await host.HoldSetupAsync();

        await host.PressEntityAsync("monitor");

        Assert.Equal(["/mnt/new"], RootFoldersNamed(host));
    }

    // The drive can have gone away after Cove found the folder.
    [Fact]
    public async Task AStudioWhoseFilesAreOnADriveThatIsAwayIsNotAdded()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartSetUpAsync(clock: clock);
        var scene = await host.Library.SceneAsync(
            ExampleLibrary.OwnedScene, await host.Library.StudioAsync(ExampleLibrary.Studio));
        var library = host.AddLibraryFolder("/mnt/usb");
        HoldsRootFolders(host, "/mnt/usb");
        var file = await host.AddFileAsync(library + "/1/scene.mp4", scene);
        await host.HoldSetupAsync();

        File.Delete(file);
        clock.Advance(TimeSpan.FromMinutes(31));
        await host.HoldSetupAsync();
        var view = await host.PressEntityAsync("monitor");

        Assert.Equal(RefusalKind.NoAgreedRootForThisEntity, view.Refusal.Kind);
        Assert.Empty(RootFoldersNamed(host));
    }

    // Read once for the job. A read for each scene would repeat the counts over the studio's files.
    [Fact]
    public async Task ASelectionOfMissingScenesReadsWhatItsAddsNameOnce()
    {
        await using var host = await StartAsync("1");
        HoldsRootFolders(host, "/mnt/data");
        string[] scenes = [ExampleLibrary.OtherScene, Scene(4), Scene(5)];
        foreach (var scene in scenes)
        {
            host.Whisparr.Knows(scene, ExampleLibrary.Studio);
        }

        await host.PostAsync<JobEnqueued>(
            "entity/studio/1/missing/bulk-monitor", new { providerSceneIds = scenes, verb = "monitor" });
        await host.RunJobsAsync();

        Assert.Equal(["/mnt/data", "/mnt/data", "/mnt/data"], RootFoldersNamed(host));
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "qualityprofile"));
    }

    // The settings page asks for the path of a library folder only where an add or a check needed it. The
    // files are counted as System: Cove leaves out the rows a caller may not see, and says nothing.
    [Fact]
    public async Task ALibraryFolderWhisparrDoesNotSeeIsLookedForAsSystemAndStoredAsRefused()
    {
        await using var host = await StartAsync();
        host.Configuration.CovePaths.Add(new CovePath { Path = "/unseen" });
        await host.Library.FileAsync("/unseen/scene.mp4", await host.Library.SceneAsync(studioId: 1), 41);
        var principals = host.Services.GetRequiredService<ICurrentPrincipalAccessor>();
        var asked = new ConcurrentQueue<PrincipalKind?>();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Route.StartsWith("filesystem", StringComparison.Ordinal))
            {
                asked.Enqueue(principals.Current?.Kind);
            }

            return Task.CompletedTask;
        };

        var view = await host.PressEntityAsync("monitor");

        Assert.Equal(RefusalKind.NoAgreedRootForThisEntity, view.Refusal.Kind);
        Assert.Equal(PrincipalKind.System, Assert.Single(asked.Distinct()));
        Assert.Equal(
            "/unseen", Assert.Single((await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals).Root);
    }

    // Such an entity keeps its own profile and root folder.
    [Fact]
    public async Task AStudioWhisparrAlreadyHasIsNotAskedWhatAnAddWouldName()
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false);

        Assert.True((await host.PressEntityAsync("monitor")).Monitored);
        Assert.DoesNotContain(
            host.Whisparr.Requests, sent => sent.ToString() is "GET qualityprofile" or "GET rootfolder");
    }

    // One studio and one performer of one scene, whose files are in a second library folder. Cove has
    // read that Whisparr sees that folder at /mnt/data.
    private static async Task<WhisparrSyncHost> StartAsync(params string[] files)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = await host.Library.SceneAsync(
            ExampleLibrary.OwnedScene,
            await host.Library.StudioAsync(ExampleLibrary.Studio),
            await host.Library.PerformerAsync(ExampleLibrary.Performer));
        if (files.Length > 0)
        {
            var library = host.AddLibraryFolder("/mnt/data");
            foreach (var file in files)
            {
                await host.AddFileAsync($"{library}/{file}.mp4", scene);
            }

            await host.PutAsync<JsonObject>(
                "addressing/folder-mappings", new { coveRoot = library, instancePath = "/mnt/data" });
        }

        await host.HoldSetupAsync();
        return host;
    }

    private static void HoldsRootFolders(WhisparrSyncHost host, params string[] rootFolders)
    {
        foreach (var rootFolder in rootFolders)
        {
            host.Whisparr.HoldsRootFolder(rootFolder);
        }
    }

    private static string Scene(int number) => "33333333-3333-4333-8333-33333333333" + number;

    private static IEnumerable<string?> RootFoldersNamed(WhisparrSyncHost host)
        => host.Whisparr.Writes
            .Where(sent => sent.ToString() is "POST studio" or "POST performer" or "POST movie")
            .Select(sent => sent.Json!["rootFolderPath"]?.GetValue<string>());
}
