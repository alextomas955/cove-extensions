using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.Options;

// The outbound pair mirrors the import refusals: one entry per root rather than per folder, so a
// library of any size leaves these the same length.
public sealed class FolderMappingOptionsTests
{
    private const string CoveRoot = "G:/Downloads/P";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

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
    public async Task ARoundTripThroughTheStoreReturnsAnEqualRecord()
    {
        var store = new FakeStore();
        var saved = Populated();

        await new OptionsStore(store, NullLogger.Instance).SaveAsync(saved, TestCt);
        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync(TestCt);

        Assert.Equal(WhisparrSyncOptions.Persisted(saved), WhisparrSyncOptions.Persisted(loaded));
        Assert.Equal(2, loaded.InstanceSettings.OutboundRefusals.Count);
        Assert.Equal(2, loaded.InstanceSettings.OutboundRefusals[0].PathsTried.Count);
        Assert.Equal("/data", Assert.Single(loaded.InstanceSettings.OutboundMappings).InstanceRoot);
    }

    [Fact]
    public async Task TheRefusalReasonRoundTripsAsAString()
    {
        var store = new FakeStore();

        await new OptionsStore(store, NullLogger.Instance).SaveAsync(Populated(), TestCt);

        var blob = await store.GetAsync(OptionsStore.Key, TestCt);
        Assert.Contains("\"nothingResolved\"", blob, StringComparison.Ordinal);
    }

    // The accessor is what does this. A property initialiser runs only for an absent key, and a
    // blob naming the member as null binds it as null.
    [Fact]
    public async Task ABlobNamingEitherCollectionAsNullBindsItAsEmpty()
    {
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key,
            """{"instanceSettings":{"outboundRefusals":null,"outboundMappings":null}}""",
            TestCt);

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync(TestCt);

        Assert.Empty(loaded.InstanceSettings.OutboundRefusals);
        Assert.Empty(loaded.InstanceSettings.OutboundMappings);
    }

    // The outer non-null restore does not descend into a collection's elements.
    [Fact]
    public async Task ABlobNamingOneEntrysPathsAsNullBindsThemAsEmpty()
    {
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key,
            """
            {"instanceSettings":{"outboundRefusals":[
              {"root":"/shared","refusal":"nothingResolved","pathsTried":null}]}}
            """,
            TestCt);

        var loaded = await new OptionsStore(store, NullLogger.Instance).LoadAsync(TestCt);

        Assert.Empty(Assert.Single(loaded.InstanceSettings.OutboundRefusals).PathsTried);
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
