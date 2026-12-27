using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class StudioDepthLockstepTests
{
    [Theory]
    [InlineData(RenamerFileKind.Video)]
    [InlineData(RenamerFileKind.Image)]
    [InlineData(RenamerFileKind.Audio)]
    [InlineData(RenamerFileKind.Text)]
    public async Task MaxDepthChain_LoadsExactlyMaxParentDepthAncestors(RenamerFileKind kind)
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var ancestors = await SeedAncestorChainAsync(db, CoveRenamerDataPort.MaxParentDepth);
        var direct = new Studio { Name = "direct", ParentId = ancestors[^1].Id };
        db.Set<Studio>().Add(direct);
        await db.SaveChangesAsync();

        int entityId = await SeedEntityWithStudioAsync(db, kind, direct.Id);

        var port = new CoveRenamerDataPort(db);
        var entity = await port.LoadEntityAsync(kind, entityId);

        Assert.NotNull(entity);
        Assert.NotNull(entity!.ParentStudios);
        Assert.Equal(CoveRenamerDataPort.MaxParentDepth, entity.ParentStudios!.Count);

        // Nearest first.
        var nearestFirst = Enumerable.Reverse(ancestors).ToList();
        for (int i = 0; i < CoveRenamerDataPort.MaxParentDepth; i++)
        {
            Assert.Equal(nearestFirst[i].Id, entity.ParentStudios[i].Id);
        }
    }

    [Fact]
    public async Task OverDepthChain_LeavesTheDeepestAncestorUnmatched()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        // A studio deeper than the limit gets no routing rule.
        var ancestors = await SeedAncestorChainAsync(db, CoveRenamerDataPort.MaxParentDepth + 1);
        var direct = new Studio { Name = "direct", ParentId = ancestors[^1].Id };
        db.Set<Studio>().Add(direct);
        await db.SaveChangesAsync();

        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath: "media/incoming", basename: "clip.mkv", title: "A Clip");
        var video = await db.Set<Video>().FirstAsync(v => v.Id == videoId);
        video.StudioId = direct.Id;
        await db.SaveChangesAsync();

        var port = new CoveRenamerDataPort(db);
        var entity = await port.LoadEntityAsync(RenamerFileKind.Video, videoId);

        Assert.NotNull(entity);
        Assert.NotNull(entity!.ParentStudios);
        Assert.Equal(CoveRenamerDataPort.MaxParentDepth, entity.ParentStudios!.Count);

        var overDepthAncestorId = ancestors[0].Id;
        Assert.DoesNotContain(entity.ParentStudios, s => s.Id == overDepthAncestorId);
    }

    // Index 0 is the root, and the last one is nearest to the entity's studio.
    private static async Task<List<Studio>> SeedAncestorChainAsync(DbContext db, int count)
    {
        var chain = new List<Studio>(count);
        int? parentId = null;
        for (int i = 0; i < count; i++)
        {
            var s = new Studio { Name = $"anc-{i}", ParentId = parentId };
            db.Set<Studio>().Add(s);
            await db.SaveChangesAsync();
            chain.Add(s);
            parentId = s.Id;
        }

        return chain;
    }

    private static async Task<int> SeedEntityWithStudioAsync(
        DbContext db, RenamerFileKind kind, int directStudioId)
    {
        var (entityId, _) = await ExecutorTestSeed.SeedEntityAsync(
            db, kind, "media/incoming", BasenameFor(kind), "An Item");

        switch (kind)
        {
            case RenamerFileKind.Video:
                (await db.Set<Video>().FirstAsync(x => x.Id == entityId)).StudioId = directStudioId;
                break;
            case RenamerFileKind.Image:
                (await db.Set<Image>().FirstAsync(x => x.Id == entityId)).StudioId = directStudioId;
                break;
            case RenamerFileKind.Audio:
                (await db.Set<Audio>().FirstAsync(x => x.Id == entityId)).StudioId = directStudioId;
                break;
            case RenamerFileKind.Text:
                (await db.Set<TextDocument>().FirstAsync(x => x.Id == entityId)).StudioId = directStudioId;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }

        await db.SaveChangesAsync();
        return entityId;
    }

    private static string BasenameFor(RenamerFileKind kind) => kind switch
    {
        RenamerFileKind.Video => "clip.mkv",
        RenamerFileKind.Image => "shot.jpg",
        RenamerFileKind.Audio => "track.mp3",
        RenamerFileKind.Text => "notes.pdf",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
