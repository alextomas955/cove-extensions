using Cove.Core.Auth;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Api;

public sealed class PreviewPlanningLoadTests
{
    // Every entity is unorganized under the only-organized gate, so each plans as a skip and the reads
    // counted are the preview's loading alone.
    private static async Task<int> PreviewReadsAsync(int entities)
    {
        using var dir = new TempDir();
        var interceptor = new CommandCountingInterceptor();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(interceptor);

        string folderPath = dir.Root.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(
            db, entities, i => (folderPath, $"raw {i}.mkv", $"Film {i}"), organized: false);

        var (ext, _) = await ExtensionHarness.CreateUninitializedAsync(new RenamerOptions { OnlyOrganized = true });

        interceptor.ReaderCount = 0;
        await ext.PreviewAsync(
            new RenamerRequest("video", [.. ids]), db,
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead), default);
        return interceptor.ReaderCount;
    }

    [Fact]
    public async Task Preview_CostsTheSameReads_ForTenTimesAsManyEntitiesInOneLoadChunk()
    {
        const int few = 12;
        const int many = 120;
        Assert.True(many <= IRenamerDataPort.LoadChunkSize, "both populations must fit one load chunk");

        int readsForFew = await PreviewReadsAsync(few);
        int readsForMany = await PreviewReadsAsync(many);

        Assert.True(readsForFew > 0, "the preview read nothing at all");
        Assert.Equal(readsForFew, readsForMany);
    }
}
