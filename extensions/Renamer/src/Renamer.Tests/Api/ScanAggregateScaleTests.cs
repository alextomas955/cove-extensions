using System.Text.Json;
using Renamer.Contracts;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Api;

public sealed class ScanAggregateScaleTests
{
    private const int LargeFixture = 10_000;

    // Room for one entry per kind and status, whatever the library holds.
    private const int BytesPerEntry = 160;

    private static int Ceiling(int kinds) =>
        512 + (kinds * BytesPerEntry * (Enum.GetValues<RenamerStatus>().Length + 1));

    private static FakeRenamerDataPort SeedLibrary(int files, string folder = "/lib")
    {
        var port = new FakeRenamerDataPort();
        int perKind = files / RenamableKinds.All.Length;
        int remainder = files % RenamableKinds.All.Length;

        for (int k = 0; k < RenamableKinds.All.Length; k++)
        {
            var kind = RenamableKinds.All[k];
            int count = perKind + (k < remainder ? 1 : 0);
            var ids = new List<int>(count);

            for (int i = 1; i <= count; i++)
            {
                int id = (k + 1) * 1_000_000 + i;
                ids.Add(id);
                port.SeedEntity(new RenamerEntity(
                    id, kind, $"Title{id}", null, null, null, true, [], [],
                    [new RenamerFile(id, kind, $"raw{id}.mkv", 1, folder, SizeBytes: 1024)]));
            }

            port.SeedAllIds(kind, [.. ids]);
        }

        return port;
    }

    private static readonly AllowedIds AllowAll = (_, ids, _) => Task.FromResult(ids);

    private static async Task<(string Json, ScanSummary Summary, FakeStore Store)> ScanAsync(
        FakeRenamerDataPort port, RenamerOptions? options = null)
    {
        var store = new FakeStore();
        var ext = ExtensionHarness.CreateUninitialized(store);
        await ext.RunScanCoreAsync(
            port, RenamableKinds.All, options ?? new RenamerOptions { FilenameTemplate = "$title" },
            AllowAll,
            new ScanRun("scale-run", null), new FakeJobProgress(), default);

        // The raw text, because its length is what must stay bounded.
        string json = (await store.GetAsync(RunSummaryStore.ScanKey))!;
        var summary = JsonSerializer.Deserialize<ScanSummary>(
            json, JsonSerializerOptions.Web)!;
        return (json, summary, store);
    }

    [Fact]
    public async Task StoredBlob_StaysUnderTheDerivedCeiling()
    {
        const int files = LargeFixture;

        var (json, summary, _) = await ScanAsync(SeedLibrary(files));

        int ceiling = Ceiling(summary.Kinds.Count);
        Assert.True(json.Length < ceiling,
            $"{files}-file scan stored {json.Length} bytes, over the derived ceiling of {ceiling}");
    }

    [Fact]
    public async Task StoredAggregate_IsExactAtTenThousandFiles()
    {
        var (_, summary, _) = await ScanAsync(SeedLibrary(LargeFixture));

        Assert.Equal(LargeFixture, summary.Kinds.Sum(k => k.StatusCounts.Sum(c => c.Count)));
    }

    [Fact]
    public async Task TenThousandFileScan_WalksPages_AndNeverAsksForEveryIdAtOnce()
    {
        var port = SeedLibrary(LargeFixture);
        await ScanAsync(port);

        int perKind = LargeFixture / RenamableKinds.All.Length;

        Assert.True(port.IdPageRequests.Count > RenamableKinds.All.Length,
            "a kind of 2500 entities cannot be walked in one page");
        Assert.All(port.IdPageRequests, r => Assert.InRange(r.Take, 1, perKind - 1));
    }

    [Fact]
    public async Task CompletedScan_WritesTheStoreExactlyOnce()
    {
        var (_, _, store) = await ScanAsync(SeedLibrary(LargeFixture));

        Assert.Equal(1, store.SetCallCount);
    }

    [Fact]
    public async Task Readback_CountsEveryFileOfATenThousandFileScan_UnderItsBucket()
    {
        var (_, summary, _) = await ScanAsync(SeedLibrary(LargeFixture));

        var view = ScanSummaryView.From(summary, RenamableKinds.All);

        Assert.Equal(
            new ScanSummaryView(LargeFixture, WillChange: LargeFixture, Attention: 0, NoChange: 0), view);
    }
}
