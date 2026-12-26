using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Addressing;

// Where Whisparr reaches a library path of Cove's. Cove asks it for one file of that path and compares
// the length, over real files. The settings page shows the answer, and a link job uses it.
public sealed class LibraryPathAgreementTests
{
    [Fact]
    public async Task ALibraryPathIsFoundWhereWhisparrHasOneOfItsFiles()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        await host.AddFileAsync(library + "/a/scene.mp4");

        var line = await ReadAsync(host);

        Assert.Equal(library, line.Root);
        Assert.Equal(LibraryPathState.Found, line.State);
        Assert.Equal(WhisparrDouble.RootFolder, line.InstancePath);
        Assert.Null(line.Refusal);
    }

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

    // Its files come first in the order of the paths.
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
    // file is on this disk the first is asked about, because Whisparr can still reach it.
    [Theory]
    [InlineData("there", "a")]
    [InlineData("deleted", "b")]
    [InlineData("replaced", "b")]
    [InlineData("all deleted", "a")]
    public async Task TheFileAskedAboutIsTheFirstThatIsStillOnTheDisk(string first, string expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = host.AddLibraryFolder();
        var b = await host.AddFileAsync(library + "/b/scene.mp4");
        var a = await host.AddFileAsync(library + "/a/scene.mp4");
        switch (first)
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
        var size = new FileInfo(library + "/held/scene.mp4").Length;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "filesystem") ? Listing(sent.Query("path")) : null;
        clock.Advance(TimeSpan.FromMinutes(31));

        Assert.Equal(root, (await ReadAsync(host)).InstancePath);
        await LinkAsync(host);

        Assert.StartsWith(
            root + "\\.wsync\\",
            Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "manualimport")).Query("folder"),
            StringComparison.Ordinal);

        HttpResponseMessage Listing(string? folder)
        {
            var files = new JsonArray();
            if (folder == root + "\\held\\")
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
        host.Configuration.CovePaths.Add(new CovePath { Path = library + "/owned" });
        host.Whisparr.HoldsRootFolder("/data/owned");
        host.Whisparr.Mount("/data/owned", library + "/owned");

        await LinkAsync(host);

        Assert.StartsWith("/data/owned/.wsync/", ImportedPath(host), StringComparison.Ordinal);
    }

    // The folder of such a file is the library path itself.
    [Fact]
    public async Task AFileDirectlyInTheLibraryFolderIsLinkedToo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await host.AddFileAsync(
            library + "/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));

        await LinkAsync(host);

        Assert.Equal(2, host.Whisparr.SceneFiles.Count);
        Assert.Single(
            WhisparrSyncHost.LinksIn(library), link => WhisparrSyncHost.IsOneFile(library + "/scene.mp4", link));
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

    // What a run asks grows with the library paths a reader set up, never with the folders in them. The
    // two requests are the path under Whisparr's root folder and the path as Cove writes it.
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
