using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class CoveDataPortRoutingFieldsTests
{
    [Fact]
    public async Task LoadEntity_Surfaces_StableStudioId_NearestFirstParentChain_AndFileSize()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath: "media/incoming", basename: "clip.mkv", title: "A Clip");

        var grandparent = new Studio { Name = "Grand Network" };
        db.Set<Studio>().Add(grandparent);
        await db.SaveChangesAsync();

        var parent = new Studio { Name = "Parent Label", ParentId = grandparent.Id };
        db.Set<Studio>().Add(parent);
        await db.SaveChangesAsync();

        var direct = new Studio { Name = "Direct Studio", ParentId = parent.Id };
        db.Set<Studio>().Add(direct);
        await db.SaveChangesAsync();

        var video = await db.Set<Video>().FirstAsync(v => v.Id == videoId);
        video.StudioId = direct.Id;
        var file = await db.Set<VideoFile>().FirstAsync(f => f.VideoId == videoId);
        file.Size = 4096;
        await db.SaveChangesAsync();

        var port = new CoveRenamerDataPort(db);
        var entity = await port.LoadEntityAsync(RenamerFileKind.Video, videoId);

        Assert.NotNull(entity);

        Assert.Equal(direct.Id, entity!.StudioId);

        // Nearest first.
        Assert.NotNull(entity.ParentStudios);
        Assert.NotEmpty(entity.ParentStudios!);
        Assert.Equal(parent.Id, entity.ParentStudios![0].Id);
        Assert.Equal(parent.Name, entity.ParentStudios[0].Name);
        Assert.Equal(grandparent.Id, entity.ParentStudios[1].Id);
        Assert.Equal(grandparent.Name, entity.ParentStudios[1].Name);

        Assert.Equal(4096, entity.Files[0].SizeBytes);
    }

    [Fact]
    public async Task LoadEntity_Surfaces_TagIdsPairedWithNames_InJoinOrder()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath: "media/incoming", basename: "clip.mkv", title: "A Clip");

        var first = new Tag { Name = "anime" };
        var second = new Tag { Name = "raw" };
        db.Set<Tag>().AddRange(first, second);
        await db.SaveChangesAsync();

        db.Set<VideoTag>().AddRange(
            new VideoTag { VideoId = videoId, TagId = first.Id },
            new VideoTag { VideoId = videoId, TagId = second.Id });
        await db.SaveChangesAsync();

        var port = new CoveRenamerDataPort(db);
        var entity = await port.LoadEntityAsync(RenamerFileKind.Video, videoId);

        Assert.NotNull(entity);
        Assert.Equal(
            [(first.Id, first.Name), (second.Id, second.Name)],
            entity!.TagRefs);
    }

    [Fact]
    public async Task LoadEntity_ABlankTagName_ArrivesAsTheCanonicalMarker_AndIsCarried()
    {
        // Cove never stores an empty tag name. It stores this marker instead and shows it as an ordinary name.
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath: "media/incoming", basename: "clip.mkv", title: "A Clip");

        var blank = new Tag { Name = "" };
        var named = new Tag { Name = "raw" };
        db.Set<Tag>().AddRange(blank, named);
        await db.SaveChangesAsync();

        db.Set<VideoTag>().AddRange(
            new VideoTag { VideoId = videoId, TagId = blank.Id },
            new VideoTag { VideoId = videoId, TagId = named.Id });
        await db.SaveChangesAsync();

        var port = new CoveRenamerDataPort(db);
        var entity = await port.LoadEntityAsync(RenamerFileKind.Video, videoId);

        Assert.NotNull(entity);
        Assert.Equal(
            [(blank.Id, TagNameRules.EmptyCanonicalName), (named.Id, named.Name)],
            entity!.TagRefs);
        Assert.Equal([TagNameRules.EmptyCanonicalName, "raw"], entity.TagNames());
    }

    [Fact]
    public async Task LoadEntities_MapsEachEntityWithItsOwnFileAndStudioChain()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var grandparent = new Studio { Name = "Grand Network" };
        db.Set<Studio>().Add(grandparent);
        await db.SaveChangesAsync();
        var parent = new Studio { Name = "Parent Label", ParentId = grandparent.Id };
        db.Set<Studio>().Add(parent);
        await db.SaveChangesAsync();
        var direct = new Studio { Name = "Direct Studio", ParentId = parent.Id };
        db.Set<Studio>().Add(direct);
        await db.SaveChangesAsync();

        var ids = new List<int>();
        for (int n = 1; n <= 3; n++)
        {
            var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
                db, folderPath: $"media/incoming/{n}", basename: $"clip{n}.mkv", title: $"Clip {n}");
            var video = await db.Set<Video>().FirstAsync(v => v.Id == videoId);
            video.StudioId = direct.Id;
            var file = await db.Set<VideoFile>().FirstAsync(f => f.VideoId == videoId);
            file.Size = 1000 + n;
            await db.SaveChangesAsync();
            ids.Add(videoId);
        }

        var port = new CoveRenamerDataPort(db);

        var batch = await port.LoadEntitiesAsync(RenamerFileKind.Video, ids);
        var byId = batch.ToDictionary(e => e.EntityId);
        Assert.Equal(3, batch.Count);

        // Compared with the seed, because both reads share one mapper. Only the bulk read can give a collection to
        // the wrong entity.
        for (int n = 1; n <= 3; n++)
        {
            Assert.True(byId.TryGetValue(ids[n - 1], out var batched));
            Assert.Equal($"Clip {n}", batched.Title);
            Assert.Equal(direct.Id, batched.StudioId);
            Assert.Equal(
                [(parent.Id, "Parent Label"), (grandparent.Id, "Grand Network")],
                batched.ParentStudios ?? []);

            var file = Assert.Single(batched.Files);
            Assert.Equal($"clip{n}.mkv", file.Basename);
            Assert.Equal($"media/incoming/{n}", file.ParentFolderPath);
            Assert.Equal(1000 + n, file.SizeBytes);
        }
    }

    [Fact]
    public async Task LoadEntities_MissingId_IsOmitted_NoNullSlot_NoThrow()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath: "media/incoming", basename: "clip.mkv", title: "A Clip");

        var port = new CoveRenamerDataPort(db);
        var result = await port.LoadEntitiesAsync(RenamerFileKind.Video, [videoId, videoId + 9999]);

        Assert.Equal(videoId, Assert.Single(result).EntityId);
    }


    [Fact]
    public async Task LoadEntity_NoStudio_YieldsNullId_EmptyParentChain_AndDoesNotThrow()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath: "media/loose", basename: "lonely.mkv", title: "No Studio");

        var port = new CoveRenamerDataPort(db);

        var entity = await port.LoadEntityAsync(RenamerFileKind.Video, videoId);

        Assert.NotNull(entity);
        Assert.Null(entity!.StudioId);
        Assert.Empty(entity.ParentStudios!);
    }
}
