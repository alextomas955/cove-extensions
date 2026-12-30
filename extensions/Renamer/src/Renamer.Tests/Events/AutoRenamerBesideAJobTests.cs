using Cove.Core.Entities;
using Cove.Core.Events;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Jobs;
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
    // With "mp4" only the subtitles would get equal names.
    [Theory]
    [InlineData("mkv")]
    [InlineData("mp4")]
    public async Task ANameTheJobStillHasToGive_IsLeftFree_AndOneUndoRestoresEverything(string lastExtension)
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
                seed, 3, i => (
                    i == 1 ? source : target, $"raw{i}." + (i == 1 ? lastExtension : "mkv"), i == 0 ? "First" : "Same"));
            seed.Set<VideoCaption>().AddRange(
                (await seed.Set<VideoFile>().Where(f => f.VideoId != ids[0]).ToListAsync()).Select(f => new VideoCaption
                {
                    FileId = f.Id,
                    Filename = Path.ChangeExtension(f.Basename, ".en.srt"),
                    LanguageCode = "en",
                    CaptionType = "srt",
                }));
            await seed.SaveChangesAsync();
        }

        string last = source + "/raw1." + lastExtension;
        string[] before =
        [
            target + "/raw0.mkv", last, source + "/raw1.en.srt", target + "/raw2.mkv", target + "/raw2.en.srt",
        ];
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

        Assert.Equal(last, File.ReadAllText(target + "/Same." + lastExtension));
        Assert.Equal(source + "/raw1.en.srt", File.ReadAllText(target + "/Same.en.srt"));
        Assert.Equal(target + "/raw2.mkv", File.ReadAllText(target + "/Same (1).mkv"));
        Assert.Equal(target + "/raw2.en.srt", File.ReadAllText(target + "/Same (1).en.srt"));

        await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions("videos.read", "videos.write"),
            new RecordingAuthorizationService(), default);
        Assert.All(before, file => Assert.Equal(file, File.ReadAllText(file)));
    }

    // The file on disk has no row, so the plan does not see it and the name is searched again before the move.
    [Fact]
    public async Task ANameTheJobStillHasToGive_IsLeftFree_WhenTheAutoRenameMustNumberAgain()
    {
        using var dir = new TempDir();
        string root = dir.Root.Replace('\\', '/');
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seed, 4, i => (root, $"raw{i}.mkv", i == 0 ? "First" : "Same"));
        }

        for (int i = 0; i < 4; i++)
        {
            dir.Touch($"raw{i}.mkv", $"{i}");
        }

        dir.Touch("Same (2).mkv", "no row");
        RenamerHost? ext = null;
        var bus = new CapturingEventBus();
        bus.OnPublish = () =>
        {
            bus.OnPublish = null;
            ext!.OnEventAsync(new Cove.Plugins.ExtensionEvent("video.updated", "video", ids[3])).GetAwaiter().GetResult();
        };
        (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title", SameVolumeConcurrency = 1 },
            bus: bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [.. ids.Take(3)], new FakeJobProgress(), default);

        Assert.Equal(
            ["1", "2", "no row", "3"],
            new[] { "Same", "Same (1)", "Same (2)", "Same (3)" }.Select(n => File.ReadAllText($"{root}/{n}.mkv")));
    }

    // Another file takes the first name while the job runs, so the job gives a file the name that it had planned for
    // the next one. That name is on the job's list, but the file already has it.
    [Fact]
    public async Task AFileThatGotANamePlannedForAnother_KeepsIt()
    {
        using var dir = new TempDir();
        string root = dir.Root.Replace('\\', '/');
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seed, 4, i => (root, $"raw{i}.mkv", i == 0 ? "First" : "Same"));
        }

        for (int i = 0; i < 4; i++)
        {
            dir.Touch($"raw{i}.mkv", $"{i}");
        }

        RenamerHost? ext = null;
        var bus = new CapturingEventBus();
        bus.OnPublish = () =>
        {
            int index = bus.Published.Count - 1;
            if (index == 0)
            {
                using var other = shared.NewContext();
                int folderId = other.Set<Folder>().Single(f => f.Path == root).Id;
                ExecutorTestSeed.SeedAdditionalFileAsync(other, folderId, ids[0], "Same.mkv").GetAwaiter().GetResult();
                dir.Touch("Same.mkv", "other");
                return;
            }

            Task.Run(() => ext!.OnEventAsync(bus.DeliveredVideoUpdate(index))).Wait(TimeSpan.FromSeconds(1));
        };
        (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title", SameVolumeConcurrency = 1 },
            bus: bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, new FakeJobProgress(), default);

        Assert.Equal(
            ["1", "2", "3"],
            Enumerable.Range(1, 3).Select(n => File.ReadAllText($"{root}/Same ({n}).mkv")));
    }

    // The job opens a batch after the auto-rename, so the undo takes the job first. The row of the auto-rename would
    // then move the file to the folder between.
    [Fact]
    public async Task AnUndoOfTheJob_AlsoSettlesTheAutoRenameMadeDuringIt()
    {
        using var dir = new TempDir();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(root + "/in");
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seed, 2, i => (i == 0 ? root + "/in" : root, $"raw{i}.mkv", $"Film {i}"));
        }

        string[] before = [root + "/in/raw0.mkv", root + "/raw1.mkv"];
        foreach (string file in before)
        {
            File.WriteAllText(file, file);
        }

        RenamerHost? ext = null;
        var bus = new CapturingEventBus();
        bus.OnPublish = () =>
        {
            var update = bus.DeliveredVideoUpdate(bus.Published.Count - 1);
            Task.Run(() => ext!.OnEventAsync(update)).Wait(TimeSpan.FromSeconds(5));
        };
        var options = new RenamerOptions
        {
            AutoRenamerOnUpdate = true,
            FilenameTemplate = "$title",
            FolderRoot = root,
            FolderTemplate = "done",
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = root + "/in",
                    Dest = new Destination { Root = root, Template = "between" },
                },
            ],
        };
        (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(shared.NewContext, options, [root], bus);

        await ext.RunRenamerKindAsync(
            new RenameRun(RenamerFileKind.Video, ids.Count, "op", options, ChunkEntities: 1),
            (_, page, _) => Task.FromResult<IReadOnlyList<int>>([.. page]), new FakeJobProgress(), default);
        Assert.True(File.Exists(root + "/done/Film 0.mkv"));

        for (int undo = 0; undo < 2; undo++)
        {
            await ext.UndoAsync(
                FakePrincipalAccessor.WithPermissions("videos.read", "videos.write"),
                new RecordingAuthorizationService(), default);
            Assert.All(before, file => Assert.Equal(file, File.ReadAllText(file)));
        }

        await using var read = shared.NewContext();
        Assert.All(
            await read.Set<RevertBatchEntity>().AsNoTracking().ToListAsync(),
            batch => Assert.Equal((1, 1), (batch.OriginalCount, batch.RestoredCount)));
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
