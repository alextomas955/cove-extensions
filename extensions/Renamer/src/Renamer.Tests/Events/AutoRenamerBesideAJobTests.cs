using Cove.Core.Entities;
using Cove.Core.Events;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

[Collection(SubstDriveScope.CollectionName)]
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

    // Without the last event, an edit made while the first file moved would be lost.
    [Fact]
    public async Task AJobWhoseLastFileOfAnItemIsGone_StillEndsWithAnEventThatAutoRenameActsOn()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        int videoId;
        await using (var seed = shared.NewContext())
        {
            (int folderId, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
                seed, dir.Root.Replace('\\', '/'), "raw.mkv", "My Film");
            await ExecutorTestSeed.SeedAdditionalFileAsync(seed, folderId, videoId, "raw.mp4");
        }

        dir.Touch("raw.mkv", "bytes");
        dir.Touch("raw.mp4", "bytes");
        var bus = new CapturingEventBus { OnPublish = () => File.Delete(Path.Combine(dir.Root, "raw.mp4")) };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, new RenamerOptions { FilenameTemplate = "$title", SameVolumeConcurrency = 1 }, bus: bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        Assert.Equal(["My Film.mkv"], Directory.GetFiles(dir.Root).Select(Path.GetFileName));
        Assert.Equal(
            [KindEvents.NotAnEdit, null],
            bus.Published.Cast<EntityEvent>().Select(e => e.Entity));
    }

    // Pairs of drives run one after another. An item split over two pairs would stay half moved until all copies
    // of the first pair are done.
    [Fact]
    public async Task AnItemWithFilesOnTwoDrives_IsFinishedBeforeTheNextItem()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var src = new TempDir();
        using var dst = new SecondVolume();
        string source = src.Root.Replace('\\', '/');
        string target = dst.Root.Replace('\\', '/').TrimEnd('/');
        Directory.CreateDirectory(target + "/incoming");
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seed, 3, i => (i == 2 ? target + "/incoming" : source, $"raw{i}.mkv", $"Film {i}"));
            await seed.Set<VideoFile>().Where(f => f.VideoId == ids[2])
                .ExecuteUpdateAsync(f => f.SetProperty(x => x.VideoId, ids[0]));
        }

        File.WriteAllText(source + "/raw0.mkv", "0");
        File.WriteAllText(source + "/raw1.mkv", "1");
        File.WriteAllText(target + "/incoming/raw2.mkv", "2");
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions
            {
                FilenameTemplate = "$title",
                FolderRoot = target,
                FolderTemplate = "films",
                FreeSpaceHeadroomBytes = 0,
                SameVolumeConcurrency = 1,
                CrossVolumeConcurrency = 1,
            },
            [source, target],
            bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0], ids[1]], new FakeJobProgress(), default);

        Assert.Equal(3, Directory.GetFiles(target + "/films").Length);
        Assert.Equal(
            [ids[0], ids[0], ids[0], ids[1]],
            bus.Published.Cast<EntityEvent>().Select(e => e.EntityId));
    }

    // The second of two equal names gets a number, but its file moves first here. The name without the number is
    // then still free, and an auto-rename that took it would leave a rename that no undo can reverse.
    [Fact]
    public async Task ANameTheJobStillHasToGive_IsLeftFree_AndOneUndoRestoresEverything()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var near = new TempDir();
        using var far = new SecondVolume();
        string target = near.Root.Replace('\\', '/');
        string source = far.Root.Replace('\\', '/').TrimEnd('/');
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seed, 3, i => (i == 1 ? source : target, $"raw{i}.mkv", i == 0 ? "First" : "Same"));
        }

        string[] before = [target + "/raw0.mkv", source + "/raw1.mkv", target + "/raw2.mkv"];
        foreach (string file in before)
        {
            File.WriteAllText(file, file);
        }

        RenamerHost? ext = null;
        var bus = new CapturingEventBus();
        bus.OnPublish = () =>
        {
            var update = bus.DeliveredVideoUpdate(bus.Published.Count - 1);
            Task.Run(() => ext!.OnEventAsync(update)).Wait(TimeSpan.FromSeconds(1));
        };
        (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions
            {
                AutoRenamerOnUpdate = true,
                FilenameTemplate = "$title",
                FolderRoot = target,
                FreeSpaceHeadroomBytes = 0,
                SameVolumeConcurrency = 1,
            },
            [source, target],
            bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, new FakeJobProgress(), default);

        Assert.Equal(source + "/raw1.mkv", File.ReadAllText(target + "/Same.mkv"));
        Assert.Equal(target + "/raw2.mkv", File.ReadAllText(target + "/Same (1).mkv"));

        await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions("videos.read", "videos.write"),
            new RecordingAuthorizationService(), default);
        Assert.All(before, file => Assert.Equal(file, File.ReadAllText(file)));
    }

    [Fact]
    public async Task AnAutoRename_LeavesTheFreeSpaceThatTheUserKeeps()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var src = new TempDir();
        using var dst = new SecondVolume();
        string source = src.Root.Replace('\\', '/');
        string target = dst.Root.Replace('\\', '/').TrimEnd('/');
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, source, "raw.mkv", "My Film");
        src.Touch("raw.mkv", "bytes");
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db,
            new RenamerOptions
            {
                AutoRenamerOnUpdate = true,
                FilenameTemplate = "$title",
                FolderRoot = target,
                FreeSpaceHeadroomBytes = long.MaxValue / 2,
            },
            source, target);

        await ext.OnEventAsync(new Cove.Plugins.ExtensionEvent("video.updated", "video", videoId));

        Assert.True(File.Exists(source + "/raw.mkv"));
        Assert.Empty(Directory.GetFiles(target));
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
