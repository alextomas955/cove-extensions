using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// The link job of one studio or performer, over a library folder on this disk. What it leaves is read
// off the disk and out of what Whisparr was asked to import.
public sealed class EntityLinkTests
{
    private const string NotLinked =
        "Some files were not linked: Cove could not create a hard link to them. Give the account Cove runs as "
            + "write access to those files.";

    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task TheFileOfASceneGetsASecondNameThatWhisparrImportsAndNoCopyIsMade(string kind)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;

        await LinkAsync(host, kind);

        var link = Assert.Single(WhisparrSyncHost.LinksIn(library));
        Assert.True(WhisparrSyncHost.IsOneFile(library + "/owned/scene.mp4", link));
        Assert.Equal(
            WhisparrDouble.RootFolder + link[library.Length..],
            Assert.Single(host.Whisparr.SceneFiles)["path"]!.GetValue<string>());
    }

    [Fact]
    public async Task ASecondRunMakesNoSecondLinkAndImportsNothing()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await LinkAsync(host, "studio");
        var links = WhisparrSyncHost.LinksIn(library);
        host.Whisparr.Forget();

        await LinkAsync(host, "studio");

        Assert.Equal(links, WhisparrSyncHost.LinksIn(library));
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "command"));
    }

    // The second file is in another folder. Neither name says which is which, so both are compared.
    [Fact]
    public async Task EveryFileOfASceneGetsItsOwnNameInOneFolder()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await host.AddFileAsync(library + "/elsewhere/scene.mp4", videoId: 1);

        var said = await LinkAsync(host, "studio");

        var links = WhisparrSyncHost.LinksIn(library);
        Assert.StartsWith("1 folder created, 2 files linked", said, StringComparison.Ordinal);
        Assert.Equal(2, links.Count);
        Assert.Single(links.Select(Path.GetDirectoryName).Distinct());
        Assert.Single(links, link => WhisparrSyncHost.IsOneFile(library + "/owned/scene.mp4", link));
        Assert.Single(links, link => WhisparrSyncHost.IsOneFile(library + "/elsewhere/scene.mp4", link));
    }

    [Fact]
    public async Task AFileRenamedSinceTheLastRunKeepsItsOneLink()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await LinkAsync(host, "studio");
        var links = WhisparrSyncHost.LinksIn(library);
        File.Move(library + "/owned/scene.mp4", library + "/owned/renamed.mp4");
        await using (var db = host.NewContext())
        {
            (await db.VideoFiles.SingleAsync(file => file.VideoId == 1, Ct)).Basename = "renamed.mp4";
            await db.SaveChangesAsync(Ct);
        }

        var said = await LinkAsync(host, "studio");

        Assert.StartsWith("1 file linked", said, StringComparison.Ordinal);
        Assert.Equal(links, WhisparrSyncHost.LinksIn(library));
    }

    // Some filesystems report a new volume number after a restart, and a link is named after it.
    [Fact]
    public async Task AFileOnAVolumeThatChangedItsNumberKeepsItsOneLink()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await LinkAsync(host, "studio");
        var link = Assert.Single(WhisparrSyncHost.LinksIn(library));
        var earlier = Path.GetDirectoryName(link)!.Replace('\\', '/') + "/1" + Path.GetFileName(link);
        File.Move(link, earlier);

        await LinkAsync(host, "studio");

        Assert.Equal([earlier], WhisparrSyncHost.LinksIn(library));
    }

    [Fact]
    public async Task AFileThatIsGoneFromTheDiskIsPassedOverAndTheRunSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        File.Delete(await host.AddFileAsync(library + "/elsewhere/scene.mp4", videoId: 1));

        var said = await LinkAsync(host, "studio");

        Assert.True(WhisparrSyncHost.IsOneFile(
            library + "/owned/scene.mp4", Assert.Single(WhisparrSyncHost.LinksIn(library))));
        Assert.EndsWith(NotLinked, said, StringComparison.Ordinal);
    }

    // A link is named after the bytes of its file and keeps the extension. No disk takes a name as long as
    // the one of the second file.
    [Fact]
    public async Task AFileTheDiskMakesNoLinkToIsPassedOverAndTheRunSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var refused = await host.AddFileAsync(library + "/a." + new string('x', 250), videoId: 1);

        var said = await LinkAsync(host, "studio");

        Assert.True(File.Exists(refused));
        Assert.True(WhisparrSyncHost.IsOneFile(
            library + "/owned/scene.mp4", Assert.Single(WhisparrSyncHost.LinksIn(library))));
        Assert.StartsWith("1 folder created, 1 file linked", said, StringComparison.Ordinal);
        Assert.EndsWith(NotLinked, said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneFileAboveEveryLinkKeepsCovesScanOut()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;

        await LinkAsync(host, "studio");

        Assert.NotEmpty(WhisparrSyncHost.LinksIn(library));
        var ignore = Assert.Single(
            Directory.GetFiles(library, TreePathGuard.IgnoreFileName, SearchOption.AllDirectories));
        Assert.Equal(library + "/.wsync/.coveignore", ignore.Replace('\\', '/'));
        Assert.Equal("*\n", await File.ReadAllTextAsync(ignore, Ct));
    }

    // The job reads the setup before it asks for the studio, and stops there where no link can be made.
    // Without the file that keeps Cove's scan out, the scan would read each link as a second file.
    [Theory]
    [InlineData("")]
    [InlineData("/" + TreePathGuard.IgnoreFileName)]
    [InlineData("/" + ExampleLibrary.OwnedScene)]
    public async Task WhereNoFolderForLinksCanBeMadeNothingIsLinkedOrImportedAndTheRunSaysWhy(string blocked)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var answer = host.Whisparr.HoldBack(HttpMethod.Get, "studio/" + ExampleLibrary.Studio);

        var running = LinkAsync(host, "studio");
        await answer.Asked;
        if (blocked.Length == 0)
        {
            WhisparrSyncHost.BlockLinksIn(library);
        }
        else if (blocked == "/" + TreePathGuard.IgnoreFileName)
        {
            File.Delete(library + "/.wsync" + blocked);
            Directory.CreateDirectory(library + "/.wsync" + blocked);
        }
        else
        {
            await File.WriteAllTextAsync(library + "/.wsync" + blocked, "in the way", Ct);
        }

        answer.Release();
        var said = await running;

        Assert.EndsWith(
            $"Nothing under {library} was linked: Cove cannot write inside that library path.",
            said,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            WhisparrSyncHost.LinksIn(library),
            link => WhisparrSyncHost.IsOneFile(library + "/owned/scene.mp4", link));
        Assert.Empty(host.Whisparr.SceneFiles);
        Assert.True(File.Exists(library + "/owned/scene.mp4"));
    }

    // A drive that is not mounted, for example. A folder made in its place would look to Cove like a
    // library path that has lost all of its files.
    [Fact]
    public async Task ALibraryFolderThatIsNotThereIsNotMade()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var absent = library + "/drive";
        host.Configuration.CovePaths.Add(new CovePath { Path = absent });
        await host.Library.FileAsync(
            absent + "/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));

        await LinkAsync(host, "studio");

        Assert.False(Directory.Exists(absent));
        Assert.True(WhisparrSyncHost.IsOneFile(
            library + "/owned/scene.mp4", Assert.Single(WhisparrSyncHost.LinksIn(library))));
    }

    [Fact]
    public async Task ARunThatIsStoppedKeepsTheLinksItMade()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await host.AddFileAsync(
            library + "/zlast/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "manualimport")
            ? stopping.CancelAsync()
            : Task.CompletedTask;

        var said = await LinkAsync(host, "studio", stopping);

        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
        Assert.StartsWith("1 folder created, 1 file linked", said, StringComparison.Ordinal);
        Assert.EndsWith(", then cancelled.", said, StringComparison.Ordinal);
        Assert.True(WhisparrSyncHost.IsOneFile(
            library + "/owned/scene.mp4", Assert.Single(WhisparrSyncHost.LinksIn(library))));
    }

    [Fact]
    public async Task AFileOnAnotherDeviceIsNotCopiedAndTheRunSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        host.PutOnAnotherDevice(library + "/drive");
        await host.AddFileAsync(
            library + "/drive/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));

        var said = await LinkAsync(host, "studio");

        Assert.True(WhisparrSyncHost.IsOneFile(
            library + "/owned/scene.mp4", Assert.Single(WhisparrSyncHost.LinksIn(library))));
        Assert.Single(host.Whisparr.SceneFiles);
        Assert.EndsWith(
            "Some files were not linked: they are on a different drive from the studio's or performer's "
                + "folder. Nothing was copied.",
            said,
            StringComparison.Ordinal);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> LinkAsync(
        WhisparrSyncHost host, string kind, CancellationTokenSource? stopping = null)
        => (await host.LinkEntityAsync(kind, stopping: stopping)).Summaries[^1];
}
