using Renamer.Execution;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class CoveRenamerDataPortReadCountTests
{
    [Fact]
    public async Task LoadEntitiesAsync_IssuesCeilOverChunk_ReaderQueries_NotOnePerId()
    {
        var interceptor = new CommandCountingInterceptor();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(interceptor);
        int n = IRenamerDataPort.LoadChunkSize + 25;
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, n, k => ($"media/{k}", $"c{k}.mkv", $"C{k}"));

        var port = new CoveRenamerDataPort(db);
        interceptor.ReaderCount = default;
        var loaded = await port.LoadEntitiesAsync(RenamerFileKind.Video, ids);

        Assert.Equal(n, loaded.Count);
        int expectedChunks = (n + IRenamerDataPort.LoadChunkSize - 1) / IRenamerDataPort.LoadChunkSize;
        // A split query: one reader for the videos and one for each included collection.
        const int readersPerChunk = 5;
        Assert.True(interceptor.ReaderCount <= expectedChunks * readersPerChunk,
            $"expected ~{expectedChunks} chunk queries, got {interceptor.ReaderCount} readers for {n} ids");
    }
}
