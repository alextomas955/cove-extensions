using Cove.Core.Auth;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Jobs;

public sealed class AuthorizedPagingTests
{
    private static async Task<IReadOnlyList<int>> SeedVideosAsync(DbContext db, string dirRoot, int count)
    {
        string folderPath = dirRoot.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, count, i => (folderPath, $"raw {i}.mkv", $"Film {i}"));
        for (int i = 0; i < count; i++)
        {
            File.WriteAllText(Path.Combine(dirRoot, $"raw {i}.mkv"), $"bytes-{i}");
        }

        return ids;
    }

    private static Task<RecordingAuthorizationService> RunOverFourVideosAsync(
        TempDir dir, params int[] deniedIndexes)
        => RunOverVideosAsync(dir, count: 4, chunkEntities: 2, deniedIndexes);

    private static async Task<RecordingAuthorizationService> RunOverVideosAsync(
        TempDir dir, int count, int chunkEntities, int[] deniedIndexes)
    {
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seedDb = shared.NewContext())
        {
            ids = await SeedVideosAsync(seedDb, dir.Root, count);
        }

        var authz = new RecordingAuthorizationService();
        foreach (int index in deniedIndexes)
        {
            authz.Denied.Add((EntityKinds.Video, ids[index]));
        }

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, options, authorization: authz);

        var caller = FakePrincipalAccessor.WithPermissions(Permissions.VideosWrite).Current;
        AllowedIds allowedIds = (kind, pageIds, token) =>
            EntityAccessGuard.AllowedOnlyAsync(
                authz, caller, kind, Permissions.VideosWrite, pageIds, token);

        await ext.RunRenamerKindAsync(
            new RenameRun(
                RenamerFileKind.Video, "op", options, ChunkEntities: chunkEntities),
            allowedIds, new FakeJobProgress(), default);

        return authz;
    }

    [Theory]
    [InlineData(new[] { 0 }, new[] { 1, 2, 3 })]
    // The whole first page is denied, and an empty page must not end the walk.
    [InlineData(new[] { 0, 1 }, new[] { 2, 3 })]
    public async Task DeniedEntitiesStayAtTheirSource_AndTheWalkRenamesTheRest(
        int[] denied, int[] expectedRenamed)
    {
        using var dir = new TempDir();

        await RunOverFourVideosAsync(dir, denied);

        foreach (int i in denied)
        {
            Assert.True(File.Exists(Path.Combine(dir.Root, $"raw {i}.mkv")), $"the denied entity {i} must not move");
            Assert.False(File.Exists(Path.Combine(dir.Root, $"Film {i}.mkv")));
        }

        foreach (int i in expectedRenamed)
        {
            Assert.True(File.Exists(Path.Combine(dir.Root, $"Film {i}.mkv")), $"Film {i}.mkv missing");
        }
    }

    [Fact]
    public async Task ALongDeniedRegion_CostsOneCallPerPage_NotOnePerDeniedEntity()
    {
        using var dir = new TempDir();

        var authz = await RunOverVideosAsync(
            dir, count: 12, chunkEntities: 4, [3, 4, 5, 6, 7, 8, 9, 10]);

        // Three pages, asked once to count the work and once to rename.
        Assert.Equal(2 * 12, authz.Asked.Count);
        Assert.Equal(2 * 3, authz.BatchCalls);
    }
}
