using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Options;

public sealed class FolderMappingOptionsTests
{
    private const string CoveRoot = "D:/Media";

    [Fact]
    public void ThePathsOneEntryKeepsAreBoundedByTheNamedConstant()
    {
        var entry = new OutboundRootRefusal
        {
            Root = CoveRoot,
            PathsTried = [.. Enumerable.Range(0, 20).Select(index => $"/data/{index}.mp4")],
        };

        Assert.Equal(OutboundRootRefusal.PathsTriedKept, entry.PathsTried.Count);
        Assert.Equal("/data/0.mp4", entry.PathsTried[0]);
    }

    [Fact]
    public void AMappingsTwoRootsAreBothNormalised()
    {
        var mapping = new OutboundRootMapping { CoveRoot = CoveRoot + "/", InstanceRoot = "/data/" };

        Assert.Equal(CoveRoot, mapping.CoveRoot);
        Assert.Equal("/data", mapping.InstanceRoot);
    }

    // A property initialiser runs only for an absent key, so a blob naming the member as null binds it
    // as null.
    [Fact]
    public async Task ABlobNamingEitherCollectionAsNullIsServedAsEmpty()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        await host.StoreBlobAsync("""{"instanceSettings":{"outboundRefusals":null,"outboundMappings":null}}""");

        var served = await host.GetAsync<FolderAgreementView>("addressing/folder-mappings");

        Assert.Empty(served.Roots);
    }
}
