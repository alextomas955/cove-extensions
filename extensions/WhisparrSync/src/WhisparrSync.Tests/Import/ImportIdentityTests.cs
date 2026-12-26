using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// Which scene a delivered file goes on, and what that scene gets from its provider.
public sealed class ImportIdentityTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string Scene = ExampleLibrary.OtherScene;

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    // Cove removes doubled identifiers by comparing the address as text, so the new one takes the
    // spelling Cove is set up with.
    [Theory]
    [InlineData("https://stashdb.org/graphql")]
    [InlineData("https://api.stashdb.org/graphql/")]
    [InlineData(IdentityEndpoint.ThePornDb)]
    public async Task ANewSceneGetsItsIdentifierAndItsDetailsOnce(string endpoint)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        if (endpoint == IdentityEndpoint.ThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        host.Configuration.Scraping.MetadataServers.Single().Endpoint = endpoint;
        await host.FinishSetupAsync();
        var delivery = Download(host);

        await host.DeliverTakenAsync(delivery);
        await host.DeliverTakenAsync(delivery);

        var added = await ArrivedAsync(host);
        var video = await host.VideoAsync(added.VideoId!.Value);
        var identity = Assert.Single(video.RemoteIds);
        Assert.Equal((endpoint, Scene), (identity.Endpoint, identity.RemoteId));
        Assert.Equal("Title from the provider", video.Title);
        Assert.Equal([(video.Id, endpoint, Scene)], host.Metadata.Merged);
    }

    // The provider's record replaces a scene's own values, so a scene the reader has in Cove is not
    // given it. The two addresses are one provider.
    [Fact]
    public async Task ASceneCoveAlreadyIdentifiesTakesTheFileAndKeepsItsOwnDetails()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = await host.Library.SceneAsync(Scene, endpoint: "https://api.stashdb.org/graphql");
        var title = (await host.VideoAsync(scene)).Title;

        await host.DeliverTakenAsync(Download(host));

        Assert.Equal(scene, (await ArrivedAsync(host)).VideoId);
        var video = await host.VideoAsync(scene);
        Assert.Equal(title, video.Title);
        Assert.Single(video.RemoteIds);
        Assert.Empty(host.Metadata.Merged);
    }

    // Cove shows the file name for a scene without a title, and its importer stores the name of the new
    // file as the title of such a scene.
    [Fact]
    public async Task ASceneWithoutATitleStaysWithoutOneWhenItIsGivenAFile()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = await host.Library.UntitledSceneAsync(Scene);
        await host.Library.ChangeAsync<Video>(scene, video => video.Date = new DateOnly(2020, 1, 1));

        await host.DeliverTakenAsync(Download(host));

        Assert.Equal(scene, (await ArrivedAsync(host)).VideoId);
        Assert.Null((await host.VideoAsync(scene)).Title);
        Assert.Empty(host.Metadata.Merged);
    }

    // A library scan can find the file before Whisparr reports it. Where the platform's file names ignore
    // case, two spellings are one file. The database changes the case of ASCII letters only. The
    // identifier of another provider is no reason to leave this one out.
    [Theory]
    [InlineData("/Café/scene.mp4", true)]
    [InlineData("/CAFÉ/scene.mp4", false)]
    public async Task AFileCoveFoundItselfIsNotAddedAgainAndItsSceneIsIdentified(string stored, bool sameSpelling)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var folder = host.LibraryFolder;
        var delivery = host.Whisparr.Downloads(Scene, Root + "/Café/scene.mp4", Now);
        var found = await host.Library.SceneAsync("a scene of ThePornDB", endpoint: IdentityEndpoint.ThePornDb);
        await host.Library.FileAsync(folder + stored, found);
        var oneFile = sameSpelling || OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

        await host.DeliverTakenAsync(delivery);

        Assert.Equal(oneFile ? 0 : 1, host.Scans.Imported.Count);
        Assert.Equal(oneFile ? 2 : 1, (await host.VideoAsync(found)).RemoteIds.Count);
        Assert.Single(host.Metadata.Merged);
    }

    // The scene is in Cove twice, so nothing says which of the two the file is for.
    [Fact]
    public async Task AFileForAnIdentifierTwoScenesCarryIsListedAndNotImported()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await host.Library.SceneAsync(Scene);
        await host.Library.SceneAsync(Scene, endpoint: "https://api.stashdb.org/graphql");

        await host.DeliverTakenAsync(Download(host));

        Assert.Empty(host.Scans.Imported);
        Assert.Equal([("", Root + "/arrived/scene.mp4", ImportRefusalCause.AmbiguousIdentity)], await host.RefusedAsync());
    }

    // The identifier on a second scene would have every later delivery refused for two of them.
    [Fact]
    public async Task AFileCoveHasOnAnotherSceneIsListedAndTheIdentifierStaysOnOne()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var folder = host.LibraryFolder;
        await host.Library.SceneAsync(Scene);
        var found = await host.Library.UntitledSceneAsync();
        var delivery = Download(host);
        await host.Library.FileAsync(folder + "/arrived/scene.mp4", found);

        await host.DeliverTakenAsync(delivery);

        Assert.Equal([("", Root + "/arrived/scene.mp4", ImportRefusalCause.HeldByAnotherVideo)], await host.RefusedAsync());
        Assert.Empty((await host.VideoAsync(found)).RemoteIds);
        Assert.Equal(found, (await ArrivedAsync(host)).VideoId);
    }

    // What Cove raises for a server that is not set up, one that is down and one that takes too long.
    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task ASceneTheProviderDidNotAnswerForGetsItsDetailsAtTheNextDelivery(Type raised)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var merging = host.Metadata.Merging;
        host.Metadata.Merging = _ => throw (Exception)Activator.CreateInstance(raised)!;
        var delivery = Download(host);

        await host.DeliverTakenAsync(delivery);
        var scene = (await ArrivedAsync(host)).VideoId!.Value;
        Assert.Equal(Scene, Assert.Single((await host.VideoAsync(scene)).RemoteIds).RemoteId);
        Assert.Single(host.Log.Lines, line => line.Message.Contains("stashdb.org applied nothing", StringComparison.Ordinal));

        host.Metadata.Merging = merging;
        await host.DeliverTakenAsync(delivery);
        await host.DeliverTakenAsync(delivery);
        Assert.Equal("Title from the provider", (await host.VideoAsync(scene)).Title);
        Assert.Equal(2, host.Metadata.Merged.Count);
        Assert.Single(host.Scans.Imported);
    }

    // The provider was never asked, so no line says that it gave nothing.
    [Fact]
    public async Task WhereCoveOffersNoReadingOfAProviderTheSceneIsImportedWithItsIdentifier()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync(
            alsoReplacing: services => services.AddScoped<IMetadataServerService>(_ => null!));

        await host.DeliverTakenAsync(Download(host));

        var video = await host.VideoAsync((await ArrivedAsync(host)).VideoId!.Value);
        Assert.Equal(Scene, Assert.Single(video.RemoteIds).RemoteId);
        Assert.Empty(await host.RefusedAsync());
        Assert.DoesNotContain(host.Log.Lines, line => line.Message.Contains("applied nothing", StringComparison.Ordinal));
    }

    // The provider answered. A line that names it would send the reader to the wrong place.
    [Fact]
    public async Task DetailsThatCouldNotBeSavedAreNotReportedAsTheProvidersFault()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        host.Metadata.Merging = video =>
        {
            video.StudioId = 99999;
            return Task.FromResult(true);
        };

        await host.DeliverTakenAsync(Download(host));

        Assert.NotNull((await ArrivedAsync(host)).VideoId);
        Assert.Single(host.Log.Lines, line => line.Message.Contains("could not be written", StringComparison.Ordinal));
        Assert.DoesNotContain(host.Log.Lines, line => line.Message.Contains("applied nothing", StringComparison.Ordinal));
    }

    private static System.Text.Json.Nodes.JsonObject Download(WhisparrSyncHost host)
        => host.Whisparr.Downloads(Scene, Root + "/arrived/scene.mp4", Now);

    private static async Task<LibraryFile> ArrivedAsync(WhisparrSyncHost host)
        => Assert.Single(
            await host.FilesAsync(), file => file.Path.EndsWith("/arrived/scene.mp4", StringComparison.Ordinal));
}
