using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Options;

// The outbound pair mirrors the import refusals: one entry per root rather than per folder, so a
// library of any size leaves these the same length.
public sealed class FolderMappingOptionsTests
{
    private const string CoveRoot = "G:/Downloads/P";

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

    [Fact]
    public async Task ARoundTripThroughTheStoreReturnsAnEqualRecordAndSpellsTheReason()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var saved = Populated();

        await host.StoreOptionsAsync(saved);
        var loaded = await host.StoredOptionsAsync();

        Assert.Equal(WhisparrSyncOptions.Persisted(saved), WhisparrSyncOptions.Persisted(loaded));
        Assert.Equal(2, loaded.InstanceSettings.OutboundRefusals.Count);
        Assert.Equal(2, loaded.InstanceSettings.OutboundRefusals[0].PathsTried.Count);
        Assert.Equal("/data", Assert.Single(loaded.InstanceSettings.OutboundMappings).InstanceRoot);
        Assert.Contains("\"nothingResolved\"", await host.StoredBlobAsync(), StringComparison.Ordinal);
    }

    // The accessor is what does this. A property initialiser runs only for an absent key, and a
    // blob naming the member as null binds it as null.
    [Fact]
    public async Task ABlobNamingEitherCollectionAsNullIsServedAsEmpty()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        await host.StoreBlobAsync("""{"instanceSettings":{"outboundRefusals":null,"outboundMappings":null}}""");

        var served = await host.GetAsync<FolderAgreementView>("addressing/folder-mappings");

        Assert.Empty(served.Roots);
    }

    // The outer non-null restore does not descend into a collection's elements.
    [Fact]
    public async Task ABlobNamingOneEntrysPathsAsNullIsServedWithNone()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var folder = host.AddLibraryFolder();
        await host.StoreBlobAsync(
            $$"""
            {
              "instanceSettings": {
                "outboundRefusals": [
                  { "root": "{{folder}}", "refusal": "nothingResolved", "pathsTried": null }
                ]
              }
            }
            """);

        var served = await host.GetAsync<FolderAgreementView>("addressing/folder-mappings");

        Assert.Empty(Assert.Single(served.Roots).PathsTried);
    }

    private static WhisparrSyncOptions Populated()
        => new()
        {
            InstanceSettings = new()
            {
                OutboundRefusals =
                [
                    new OutboundRootRefusal
                    {
                        Root = CoveRoot,
                        Refusal = FolderAgreementRefusal.NothingResolved,
                        PathsTried = ["/data/Blue Harbor/a.mp4", "/mnt/Blue Harbor/a.mp4"],
                    },
                    new OutboundRootRefusal
                    {
                        Root = "/shared",
                        Refusal = FolderAgreementRefusal.ProbeCouldNotBeRead,
                    },
                ],
                OutboundMappings =
                [
                    new OutboundRootMapping { CoveRoot = CoveRoot, InstanceRoot = "/data" },
                ],
            },
        };
}
