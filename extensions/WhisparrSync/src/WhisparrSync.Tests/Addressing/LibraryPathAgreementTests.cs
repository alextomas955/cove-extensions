using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Addressing;

// Cove asks Whisparr for one file of the library path and compares the length, over real files.
public sealed class LibraryPathAgreementTests
{
    // A file of the same name is not the same file, and a folder can have the name of a file.
    [Theory]
    [InlineData("nothing")]
    [InlineData("another length")]
    [InlineData("a folder")]
    public async Task WhatIsNotThatFileIsNotTakenForIt(string there)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        await host.AddFileAsync(library + "/a/scene.mp4");
        var elsewhere = library + "/elsewhere";
        host.Whisparr.Mount(WhisparrDouble.RootFolder, elsewhere);
        switch (there)
        {
            case "another length":
                Directory.CreateDirectory(elsewhere + "/a");
                await File.WriteAllTextAsync(elsewhere + "/a/scene.mp4", "another scene", Ct);
                break;
            case "a folder":
                Directory.CreateDirectory(elsewhere + "/a/scene.mp4");
                break;
        }

        var line = await ReadAsync(host);

        Assert.Null(line.InstancePath);
        Assert.Equal(FolderAgreementRefusal.NothingResolved, line.Refusal);
        Assert.Equal([WhisparrDouble.RootFolder + "/a/scene.mp4", library + "/a/scene.mp4"], line.PathsTried);
    }

    // Its file is the newest, which is the one that is asked about.
    [Fact]
    public async Task AFolderBesideTheLibraryPathWithALongerNameIsNotReadAsPartOfIt()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        await host.AddFileAsync(library + "/a/scene.mp4");
        await host.AddFileAsync(library + "-beside/a/scene.mp4");
        try
        {
            Assert.Equal(WhisparrDouble.RootFolder, (await ReadAsync(host)).InstancePath);
        }
        finally
        {
            Directory.Delete(library + "-beside", recursive: true);
        }
    }

    [Fact]
    public async Task ALibraryPathWithNoFileIsNotAskedAbout()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.AddLibraryFolder();

        var line = await ReadAsync(host);

        Assert.Equal(FolderAgreementRefusal.NoFileToProbeWith, line.Refusal);
        Assert.Empty(host.Whisparr.FoldersListed);
    }

    // An answer that could not be read says nothing about where the files are.
    [Theory]
    [InlineData("filesystem", 200, "[]", FolderAgreementRefusal.ProbeCouldNotBeRead)]
    [InlineData("filesystem", 500, "", FolderAgreementRefusal.ProbeCouldNotBeRead)]
    [InlineData("rootfolder", 500, "", FolderAgreementRefusal.ProbeCouldNotBeRead)]
    [InlineData("rootfolder", 200, "[]", FolderAgreementRefusal.InstanceDeclaresNoRoot)]
    public async Task AnAnswerThatCouldNotBeReadIsToldApartFromOneThatNamesNoFolder(
        string route, int status, string body, FolderAgreementRefusal expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.AddFileAsync(host.AddLibraryFolder() + "/a/scene.mp4");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, route)
            ? WhisparrDouble.Json((HttpStatusCode)status, body)
            : null;

        var line = await ReadAsync(host);

        Assert.Null(line.InstancePath);
        Assert.Equal(expected, line.Refusal);
    }

    // A library can keep all its files in one folder.
    [Fact]
    public async Task AFileIsFoundInAFolderWhoseListIsLongerThanAnAnswerHeldWhole()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = await host.AddFileAsync(host.AddLibraryFolder() + "/a/scene.mp4");
        var size = new FileInfo(scene).Length;
        var folder = WhisparrDouble.RootFolder + "/a/";
        var longName = new string('x', 1000);
        var others = Enumerable.Range(0, (int)(WhisparrTransport.MaxResponseBytes / longName.Length))
            .Select(other => new JsonObject { ["path"] = folder + longName + other, ["size"] = 1 });
        var listing = new JsonObject
        {
            ["directories"] = new JsonArray(new JsonObject { ["path"] = folder + "scene.mp4" }),
            ["files"] = new JsonArray([.. others, new JsonObject { ["path"] = folder + "scene.mp4", ["size"] = size }]),
        }.ToJsonString();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "filesystem") && sent.Query("path") == folder
            ? WhisparrDouble.Json(HttpStatusCode.OK, listing)
            : null;

        Assert.Equal(WhisparrDouble.RootFolder, (await ReadAsync(host)).InstancePath);
    }

    // A file deleted or replaced since the last scan is one Whisparr cannot have at that length. Where no
    // file is on this disk the newest is asked about, because Whisparr can still reach it.
    [Theory]
    [InlineData("there", "a")]
    [InlineData("deleted", "b")]
    [InlineData("replaced", "b")]
    [InlineData("all deleted", "a")]
    public async Task TheFileAskedAboutIsTheNewestThatIsStillOnTheDisk(string newest, string expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        var b = await host.AddFileAsync(library + "/b/scene.mp4");
        var a = await host.AddFileAsync(library + "/a/scene.mp4");
        switch (newest)
        {
            case "deleted":
                File.Delete(a);
                break;
            case "replaced":
                await File.WriteAllTextAsync(a, "another scene", Ct);
                break;
            case "all deleted":
                File.Delete(a);
                File.Delete(b);
                break;
        }

        await ReadAsync(host);

        Assert.Equal($"{WhisparrDouble.RootFolder}/{expected}/", host.Whisparr.FoldersListed[0]);
    }

    // Whisparr can have only its root folder, and Cove a library path with other folders beside that one. So a
    // newer file there says nothing about Whisparr.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileInARootFolderOfWhisparrIsAskedAboutBeforeANewerOneBesideIt(bool isMapped)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        await host.AddFileAsync(library + "/scenes/a/scene.mp4");
        await host.AddFileAsync(library + "/beside/b/scene.mp4");
        var spelled = isMapped ? "/stated" : library;
        host.Whisparr.Mount(WhisparrDouble.RootFolder, library + "/nowhere");
        host.Whisparr.Mount(spelled + "/scenes", library + "/scenes");
        host.Whisparr.RootFolders.Single()!["path"] = spelled + "/scenes";
        if (isMapped)
        {
            await host.PutAsync<FolderMappingSaveResult>(
                "addressing/folder-mappings", new FolderMappingSaveRequest(library, spelled));
        }

        Assert.Equal(spelled, (await ReadAsync(host)).InstancePath?.Replace('\\', '/'));
    }

    // Whisparr can have one of two drives that Cove has in one library path.
    [Theory]
    [InlineData(true, FolderAgreementRefusal.NoFileOnDisk)]
    [InlineData(false, FolderAgreementRefusal.NothingResolved)]
    public async Task ThePathIsNotCalledWrongWhereTheFilesOfTheRootFolderAreNotOnDisk(
        bool isAway, FolderAgreementRefusal expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        var scene = await host.AddFileAsync(library + "/one/a/scene.mp4");
        await host.AddFileAsync(library + "/two/b/scene.mp4");
        host.Whisparr.Mount(WhisparrDouble.RootFolder, library + "/nowhere");
        host.Whisparr.RootFolders.Single()!["path"] = library + "/one";
        if (isAway)
        {
            File.Delete(scene);
        }

        Assert.Equal(expected, (await ReadAsync(host)).Refusal);
    }

    [Fact]
    public async Task ARootFolderInOneOfTwoLibraryPathsThatDifferOnlyInCaseIsNotReadAsInTheOther()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var one = host.AddLibraryFolder();
        var two = host.AddCapitalsOf(one, "/mnt/two");
        await host.AddFileAsync(two + "/b/scene.mp4");
        await host.AddFileAsync(one + "/scenes/a/scene.mp4");
        host.Whisparr.Mount(WhisparrDouble.RootFolder, one + "/nowhere");
        host.Whisparr.Mount(one + "/scenes", one + "/scenes");
        host.Whisparr.RootFolders.Single()!["path"] = one + "/scenes";

        var roots = (await host.GetAsync<FolderAgreementView>("addressing/folder-mappings")).Roots;

        Assert.Equal([one, null], roots.Select(root => root.InstancePath));
    }

    // A deleted folder can hold more files than are looked at.
    [Fact]
    public async Task ManyMissingFilesDoNotHideANewerOneThatIsThere()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        for (var missing = 0; missing < SampleFilePort.FilesLookedAt; missing++)
        {
            await host.Library.FileAsync($"{library}/a/{missing}.mp4", videoId: null, size: 1);
        }

        await host.AddFileAsync(library + "/b/scene.mp4");

        Assert.Equal(WhisparrDouble.RootFolder, (await ReadAsync(host)).InstancePath);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("\\")]
    public async Task ALibraryPathIsReadHoweverItsSeparatorsAreWritten(string separator)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        await host.AddFileAsync(library + "/a/scene.mp4");
        host.Configuration.CovePaths.Single().Path = library.Replace("/", separator, StringComparison.Ordinal) + separator;

        Assert.Equal(WhisparrDouble.RootFolder, (await ReadAsync(host)).InstancePath);
    }

    // Whisparr on Windows lists nothing for a folder written with forward slashes, and takes no file from
    // one.
    [Theory]
    [InlineData("E:\\media")]
    [InlineData("\\\\nas\\media")]
    public async Task AWhisparrOnWindowsIsAskedInItsOwnSeparators(string root)
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var library = await host.FinishSetupAsync();
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));
        await host.AddFileAsync(
            library + "/owned/scene.mp4",
            await host.Library.SceneAsync(
                ExampleLibrary.OwnedScene, await host.Library.StudioAsync(ExampleLibrary.Studio)));
        host.Whisparr.RootFolders.Single()!["path"] = root;
        var size = new FileInfo(library + "/owned/scene.mp4").Length;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "filesystem") ? Listing(sent.Query("path")) : null;
        clock.Advance(TimeSpan.FromMinutes(31));

        Assert.Equal(root, (await ReadAsync(host)).InstancePath);
        await LinkAsync(host);

        Assert.StartsWith(
            root + "\\owned\\",
            Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "manualimport")).Query("folder"),
            StringComparison.Ordinal);

        HttpResponseMessage Listing(string? folder)
        {
            var files = new JsonArray();
            if (folder == root + "\\owned\\")
            {
                files.Add(new JsonObject { ["path"] = folder + "scene.mp4", ["size"] = size });
            }

            return WhisparrDouble.Json(HttpStatusCode.OK, new JsonObject { ["files"] = files }.ToJsonString());
        }
    }

    [Fact]
    public async Task AWholeDriveOfWhisparrsIsAskedForWithOneSeparator()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        await host.AddFileAsync(host.AddLibraryFolder() + "/scene.mp4");
        host.Whisparr.RootFolders.Single()!["path"] = "E:\\";

        await ReadAsync(host);

        Assert.Equal("E:\\", host.Whisparr.FoldersListed[0]);
    }

    // The path below the inner folder is the one Whisparr can have. Below the outer one it starts with a
    // folder that is already in Whisparr's own root folder.
    [Fact]
    public async Task AFileInsideTwoLibraryPathsIsReachedThroughTheInnerOne()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await host.Library.ForgetFileAsync(library + "/owned/scene.mp4");
        await host.AddFileAsync(library + "/owned/inner/scene.mp4", videoId: 1);
        host.Configuration.CovePaths.Add(new CovePath { Path = library + "/owned" });
        host.Whisparr.HoldsRootFolder("/data/owned");
        host.Whisparr.Mount("/data/owned", library + "/owned");

        await LinkAsync(host);

        Assert.Equal("/data/owned/inner/scene.mp4", ImportedPath(host));
    }

    // Whisparr refuses a root folder as the folder of a scene.
    [Fact]
    public async Task AFileDirectlyInARootFolderIsNotLinkedAndTheRunSaysWhatToDo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await host.AddFileAsync(
            host.LibraryFolder + "/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));

        var said = await LinkAsync(host);

        Assert.Single(host.Whisparr.SceneFiles);
        Assert.EndsWith(
            " Some files were not linked, because they are directly in a Whisparr root folder. Move the files in a "
                + "root folder into a subfolder.",
            said,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileInNoLibraryPathIsNotLinkedAndTheRunSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var outside = library + "-outside";
        await host.AddFileAsync(
            outside + "/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));
        try
        {
            var said = await LinkAsync(host);

            Assert.EndsWith("These folders are not in a Cove library path.", said, StringComparison.Ordinal);
            Assert.Single(host.Whisparr.SceneFiles);
            Assert.Equal([outside + "/scene.mp4"], Directory.GetFiles(outside).Select(path => path.Replace('\\', '/')));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    // What a run asks grows with the library paths the user set up, never with the folders in them.
    // The two requests are the path under Whisparr's root folder and the path as Cove writes it.
    [Fact]
    public async Task ManyFoldersInOneLibraryPathAreAskedAboutOnce()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var library = await host.FinishSetupAsync();
        foreach (var scene in new[] { "a", "b", "c", "d" })
        {
            host.Whisparr.Knows(scene);
            await host.AddFileAsync($"{library}/{scene}/scene.mp4", await host.Library.SceneAsync(scene));
        }

        await host.PostAsync<SyncEnqueued>("sync/run", new { alsoMonitor = false });
        clock.Advance(TimeSpan.FromMinutes(31));
        host.Whisparr.Forget();
        await host.RunJobsAsync();

        Assert.Equal(4, host.Whisparr.SceneFiles.Count);
        Assert.Equal(2, host.Whisparr.FoldersListed.Count);
    }

    // A folder that comes back in Whisparr is noticed soon. One that was found stays where it is for
    // longer, because a run asks for it again for every folder it links.
    [Theory]
    [InlineData(true, 30)]
    [InlineData(false, 2)]
    public async Task WhereALibraryPathIsIsAskedAgainOnlyOnceTheAnswerIsOld(bool found, int minutes)
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var library = host.AddLibraryFolder();
        await host.AddFileAsync(library + "/a/scene.mp4");
        if (!found)
        {
            host.Whisparr.Mount(WhisparrDouble.RootFolder, library + "/elsewhere");
        }

        await ReadAsync(host);
        var once = host.Whisparr.FoldersListed.Count;
        clock.Advance(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1));
        await ReadAsync(host);
        Assert.Equal(once, host.Whisparr.FoldersListed.Count);

        clock.Advance(TimeSpan.FromSeconds(1));
        await ReadAsync(host);
        Assert.Equal(2 * once, host.Whisparr.FoldersListed.Count);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<FolderAgreementRootLine> ReadAsync(WhisparrSyncHost host)
        => Assert.Single((await host.GetAsync<FolderAgreementView>("addressing/folder-mappings")).Roots);

    private static async Task<string> LinkAsync(WhisparrSyncHost host)
        => (await host.LinkEntityAsync()).Summaries[^1];

    private static string ImportedPath(WhisparrSyncHost host)
        => Assert.Single(host.Whisparr.SceneFiles)["path"]!.GetValue<string>();
}
