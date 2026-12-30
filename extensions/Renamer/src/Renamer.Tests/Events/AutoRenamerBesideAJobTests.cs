using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

public sealed class AutoRenamerBesideAJobTests
{
    // The job reports the item once per file. An auto-rename that acted on the first report would move the files
    // that the job has still to move.
    [Fact]
    public async Task AJobOverAnItemWithSeveralFiles_MovesEachFileItself_InOneUndoBatch()
    {
        string[] files = ["raw.mkv", "raw.mp4", "raw.avi"];
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        int videoId;
        await using (var seed = shared.NewContext())
        {
            (int folderId, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
                seed, dir.Root.Replace('\\', '/'), files[0], "My Film");
            await ExecutorTestSeed.SeedAdditionalFileAsync(seed, folderId, videoId, files[1]);
            await ExecutorTestSeed.SeedAdditionalFileAsync(seed, folderId, videoId, files[2]);
        }

        foreach (string file in files)
        {
            dir.Touch(file, file);
        }

        RenamerHost? ext = null;
        var bus = new CapturingEventBus();
        // Waits, so that an auto-rename that did act would get ahead of the job.
        bus.OnPublish = () =>
        {
            var update = bus.DeliveredVideoUpdate(bus.Published.Count - 1);
            Task.Run(() => ext!.OnEventAsync(update)).Wait(TimeSpan.FromSeconds(1));
        };
        (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title", SameVolumeConcurrency = 1 },
            bus: bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        Assert.Equal(
            ["My Film.avi", "My Film.mkv", "My Film.mp4"],
            Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(3, bus.Published.Count);
        await using var read = shared.NewContext();
        var batch = Assert.Single(await read.Set<RevertBatchEntity>().AsNoTracking().ToListAsync());
        Assert.Equal(3, batch.OriginalCount);
    }
}
