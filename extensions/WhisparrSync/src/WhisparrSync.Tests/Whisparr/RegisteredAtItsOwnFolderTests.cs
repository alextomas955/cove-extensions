using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The scene this product registers is registered at the folder it built for it, with the root
// beside it.
public sealed class RegisteredAtItsOwnFolderTests
{
    private const string InstanceRoot = "/config/library";

    private const string EntityFolder = InstanceRoot + "/.wsync/tt1234567";

    private const string SceneForeignId = "9f0d6f27-1f3a-4a5f-8b21-6b2d3a5f9c10";

    private static readonly AddDefaults AtItsOwnFolder =
        new(4, InstanceRoot, EntityFolder);

    private static readonly AddDefaults AtTheRootAlone = new(4, InstanceRoot);

    // The instance derives the root from the path, so the two have to agree; the root is sent
    // beside the path because it states which of the instance's roots this product meant.
    [Fact]
    public void TheSceneAddCarriesTheFolderAndTheRootTogether()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, AtItsOwnFolder));

        Assert.Equal(EntityFolder, body["path"]!.GetValue<string>());
        Assert.Equal(InstanceRoot, body["rootFolderPath"]!.GetValue<string>());
    }

    // A body composed with no folder has to keep the shape it had before this product built any,
    // so an entity whose root never settled still registers the way it used to.
    [Fact]
    public void AnAddComposedWithNoFolderNamesNoPathAtAll()
        => Assert.False(
            ComposedBody.Of(WhisparrBodyProjector.AddScene(SceneForeignId, monitored: false, AtTheRootAlone))
                .ContainsKey("path"));

    // The schema a studio is registered under declares no path member at all, so a folder is not
    // expressible there and is never composed for one, even when the defaults carry one.
    [Fact]
    public void AStudioAddNamesNoPathEvenGivenAFolder()
    {
        Assert.False(
            ComposedBody.Of(WhisparrBodyProjector.AddStudio(
                    SceneForeignId, MonitorScope.FutureScenes, AtItsOwnFolder, DateTimeOffset.UnixEpoch))
                .ContainsKey("path"));
        Assert.False(
            ComposedBody.Of(WhisparrBodyProjector.TrackStudio(SceneForeignId, AtItsOwnFolder))
                .ContainsKey("path"));
    }
}
