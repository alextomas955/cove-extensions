using Cove.Core.Entities;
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
        await using var read = shared.NewContext();
        var batch = Assert.Single(await read.Set<RevertBatchEntity>().AsNoTracking().ToListAsync());
        Assert.Equal(3, batch.OriginalCount);
    }

    // The job plans all items first, so it gives this item the title from before the edit.
    [Theory]
    [InlineData("raw.mkv")]
    [InlineData("raw.mkv", "raw.mp4")]
    public async Task AnItemEditedWhileTheJobRuns_GetsTheNameFromTheEdit(params string[] files)
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seed, 2, i => (dir.Root, i == 0 ? "first.mkv" : files[0], i == 0 ? "First" : "Old"));
            int folderId = (await seed.Set<VideoFile>().SingleAsync(f => f.VideoId == ids[1])).ParentFolderId;
            foreach (string file in files.Skip(1))
            {
                await ExecutorTestSeed.SeedAdditionalFileAsync(seed, folderId, ids[1], file);
            }
        }

        foreach (string file in files.Append("first.mkv"))
        {
            dir.Touch(file, file);
        }

        RenamerHost? ext = null;
        var bus = new CapturingEventBus();
        bus.OnPublish = () =>
        {
            int index = bus.Published.Count - 1;
            if (index == 0)
            {
                using var edit = shared.NewContext();
                edit.Set<Video>().Where(v => v.Id == ids[1]).ExecuteUpdate(v => v.SetProperty(x => x.Title, "New"));
            }

            Task.Run(() => ext!.OnEventAsync(bus.DeliveredVideoUpdate(index))).Wait(TimeSpan.FromSeconds(1));
        };
        (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title", SameVolumeConcurrency = 1 },
            bus: bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, new FakeJobProgress(), default);

        Assert.Equal(
            files.Select(f => "New" + Path.GetExtension(f)).Prepend("First.mkv").Order(StringComparer.Ordinal),
            Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }
}
