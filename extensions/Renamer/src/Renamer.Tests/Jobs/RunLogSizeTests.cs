using Cove.Core.Auth;
using Cove.Plugins;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Jobs;

// Cove writes Information and above to its console, a daily file and the log page.
public sealed class RunLogSizeTests
{
    [Fact]
    public async Task ADryRun_WritesNoLinePerItem()
        => Assert.Equal(await LinesOfADryRunAsync(videos: 1), await LinesOfADryRunAsync(videos: 3));

    [Fact]
    public async Task ARename_WritesOneLinePerRenamedFile()
        => Assert.Equal(await LinesOfARenameAsync(videos: 1) + 2, await LinesOfARenameAsync(videos: 3));

    private static Task<int> LinesOfADryRunAsync(int videos) => LinesOfAsync(videos, (ext, _) =>
        ext.RunScanLibraryJobAsync(
            CovePrincipal.System(), [RenamerFileKind.Video], null, new ScanRun("run", null), new FakeJobProgress(), default));

    private static Task<int> LinesOfARenameAsync(int videos) => LinesOfAsync(videos, (ext, ids) =>
        ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, new FakeJobProgress(), default));

    private static async Task<int> LinesOfAsync(int videos, Func<Renamer, IReadOnlyList<int>, Task> run)
    {
        using var dir = new TempDir();
        await using var library = await LibraryDatabase.CreateAsync();
        var log = new CapturingLogger<Renamer>();
        library.Log = log;

        IReadOnlyList<int> ids;
        await using (var seed = library.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seed, videos, i => (dir.Root, $"raw {i}.mkv", $"Film {i}"));
        }

        for (int i = 0; i < videos; i++)
        {
            dir.Touch($"raw {i}.mkv", "bytes");
        }

        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(
            new RenamerOptions { FilenameTemplate = "$title", SameVolumeConcurrency = 1 });
        var ext = RenamerFixture.Create();
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(library.BuildProvider());

        log.Entries.Clear();
        await run(ext, ids);
        return log.Entries.Count(e => e.Level >= LogLevel.Information);
    }
}
