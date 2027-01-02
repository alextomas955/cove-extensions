using WhisparrSync.Contracts;
using WhisparrSync.Releases;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Releases;

public sealed class FoundReleaseStoreTests
{
    private static readonly ReleaseSearchKey Key = new("http://whisparr", "scene");

    // Whisparr answers that the old list is gone while another browser has started a new search.
    [Fact]
    public void AListThatIsGoneTakesNoNewerSearchWithIt()
    {
        var store = new FoundReleaseStore(TimeProvider.System);
        var scene = new SceneToFind(1, "A title", null, null, [], HasFile: false);
        var old = new ReleaseSearchEnd(RefusalKind.None, DateTimeOffset.UtcNow, scene, []);
        store.Begin(Key, scene, _ => false, () => "first");
        store.End(Key, old);

        store.Begin(Key, scene, _ => false, () => "second");
        store.Forget(Key, old);

        Assert.Equal("second", store.Of(Key)?.JobId);
    }
}
