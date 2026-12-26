using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// The link job of one studio or performer, over a library folder on this disk. What it leaves is read
// off the disk and out of what Whisparr was asked to import.
public sealed class EntityLinkTests
{
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task TheFileOfASceneGetsASecondNameThatWhisparrImportsAndNoCopyIsMade(string kind)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.Configuration.CovePaths.Single().Path;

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
        var library = host.Configuration.CovePaths.Single().Path;
        await LinkAsync(host, "studio");
        var links = WhisparrSyncHost.LinksIn(library);
        host.Whisparr.Forget();

        await LinkAsync(host, "studio");

        Assert.Equal(links, WhisparrSyncHost.LinksIn(library));
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "command"));
    }

    // The job reads the setup before it asks for the studio, and stops there where no link can be made.
    [Fact]
    public async Task WhereNoFolderForLinksCanBeMadeNothingIsLinkedOrImportedAndTheRunSaysWhy()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.Configuration.CovePaths.Single().Path;
        var answer = host.Whisparr.HoldBack(HttpMethod.Get, "studio/" + ExampleLibrary.Studio);

        var running = LinkAsync(host, "studio");
        await answer.Asked;
        WhisparrSyncHost.BlockLinksIn(library);
        answer.Release();
        var said = await running;

        Assert.EndsWith(
            $"Nothing under {library} was linked: Cove cannot write inside that library path.",
            said,
            StringComparison.Ordinal);
        Assert.Empty(WhisparrSyncHost.LinksIn(library));
        Assert.Empty(host.Whisparr.SceneFiles);
        Assert.True(File.Exists(library + "/owned/scene.mp4"));
    }

    [Fact]
    public async Task AFileOnAnotherDeviceIsNotCopiedAndTheRunSaysSo()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.Configuration.CovePaths.Single().Path;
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

    private static async Task<string> LinkAsync(WhisparrSyncHost host, string kind)
    {
        Assert.NotNull((await host.PostAsync<ReflectOwnedEnqueued>($"entity/{kind}/1/reflect-owned")).JobId);
        return (await host.RunJobsAsync()).Summaries[^1];
    }
}
