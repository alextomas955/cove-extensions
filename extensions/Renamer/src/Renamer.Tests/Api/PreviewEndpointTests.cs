using System.Text.Json;
using Cove.Core.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;

namespace Renamer.Tests.Api;

[Collection(SubstDriveScope.CollectionName)]
public sealed class PreviewEndpointTests
{
    private static async Task<RenamerHost> BuildExtensionAsync() =>
        (await ExtensionHarness.CreateUninitializedAsync(new RenamerOptions { FilenameTemplate = "$title" })).Extension;

    private static string SrcRoot =>
        OperatingSystem.IsWindows() ? @"C:\library\incoming" : "/srv/library/incoming";

    private static string Fwd(string p) => p.Replace('\\', '/');

    // Asserted as Ok, because the refusal is an IValueHttpResult too.
    private static async Task<PreviewResponse> PreviewVideoAsync(
        RenamerHost ext, DbContext db, int videoId)
    {
        var principal = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);
        var result = await ext.PreviewAsync(
            new RenamerRequest("video", [videoId]), db, principal, default);

        return Assert.IsType<Ok<PreviewResponse>>(Unwrap(result)).Value!;
    }

    private static async Task AssertFileUnchangedAsync(
        DbContext db, int fileId, (string Basename, string Path) before)
    {
        Assert.Equal(before, await ExecutorTestSeed.ReadFileAsync(db, fileId));
    }

    // An older version stored a null that a client sent. An empty regex would match every folder.
    [Theory]
    [InlineData("""{"FieldReplacers":[{"TargetToken":"title","Find":null,"Replace":"x"}]}""")]
    [InlineData("""{"PathDestinations":[{"Pattern":null,"Dest":{"Root":"/elsewhere"}}]}""")]
    [InlineData("""{"PathDestinations":[{"Pattern":null,"IsRegex":true,"Dest":{"Root":"/elsewhere"}}]}""")]
    [InlineData("""{"ExcludePaths":[{"Pattern":null}]}""")]
    [InlineData("""{"ExcludePaths":[{"Pattern":null,"IsRegex":true}]}""")]
    public async Task PreviewAsync_ARuleStoredWithANullInIt_IsSkippedAndTheRenameIsPlanned(string rules)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "raw one.mkv", "First Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw one.mkv"), "video-bytes");
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, """{"FilenameTemplate":"$title",""" + rules[1..]);

        var response = await PreviewVideoAsync(ExtensionHarness.CreateUninitialized(store), db, videoId);

        var item = Assert.Single(response.Items);
        Assert.Equal((RenamerStatus.Rename, "First Film.mkv"), (item.Status, item.NewBasename));
    }

    // Without a root a destination stays under the file's own library path. Without a template as well, the
    // item stays in its folder.
    [Theory]
    [InlineData("""{"Root":null,"Template":"$title"}""", "First Film")]
    [InlineData("""{"Root":null,"Template":null}""", "incoming")]
    public async Task PreviewAsync_AStudioDestinationStoredWithANullInIt_KeepsTheItemUnderItsOwnLibraryPath(
        string destination, string folderBelow)
    {
        using var dir = new TempDir();
        string root = dir.Root.Replace('\\', '/');
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string incoming = Directory.CreateDirectory(Path.Combine(dir.Root, "incoming")).FullName;
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, incoming.Replace('\\', '/'), "raw one.mkv", "First Film");
        var studio = new Cove.Core.Entities.Studio { Name = "Acme" };
        db.Add(studio);
        (await db.Set<Cove.Core.Entities.Video>().SingleAsync(video => video.Id == videoId)).Studio = studio;
        await db.SaveChangesAsync();
        File.WriteAllText(Path.Combine(incoming, "raw one.mkv"), "video-bytes");
        var (extension, store) = await ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions(), root);
        await store.SetAsync(
            OptionsStore.Key,
            $$"""{"StudioDestinations":{"{{studio.Id}}":{{destination}} },"FilenameTemplate":"$title"}""");

        var item = Assert.Single((await PreviewVideoAsync(extension, db, videoId)).Items);

        Assert.Equal($"{root}/{folderBelow}/First Film.mkv", item.NewFullPath.Replace('\\', '/'));
    }

    // A rule with no destination says to leave the item in its folder, and not to use the default one.
    [Fact]
    public async Task PreviewAsync_APathRuleStoredWithANullDestination_LeavesTheItemInItsFolder()
    {
        using var dir = new TempDir();
        string root = dir.Root.Replace('\\', '/');
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string incoming = Directory.CreateDirectory(Path.Combine(dir.Root, "incoming")).FullName.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, incoming, "raw one.mkv", "First Film");
        File.WriteAllText(Path.Combine(incoming, "raw one.mkv"), "video-bytes");
        var (extension, store) = await ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions(), root);
        await store.SetAsync(
            OptionsStore.Key,
            $$"""
            {"PathDestinations":[{"Pattern":"{{incoming}}","Dest":null}],
             "DefaultDestination":{"Root":"{{root}}","Template":"elsewhere"},"FilenameTemplate":"$title"}
            """);

        var item = Assert.Single((await PreviewVideoAsync(extension, db, videoId)).Items);

        Assert.Equal($"{incoming}/First Film.mkv", item.NewFullPath.Replace('\\', '/'));
    }

    [Fact]
    public async Task PreviewAsync_WithVideosRead_ReturnsPlanItems_AndMutatesNothing()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        // The source must exist on disk, or the item is a skip.
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath, "raw one.mkv", "First Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw one.mkv"), "video-bytes");
        var before = await ExecutorTestSeed.ReadFileAsync(db, fileId);

        var ext = await BuildExtensionAsync();
        var response = await PreviewVideoAsync(ext, db, videoId);
        var item = Assert.Single(response.Items);
        Assert.Equal(fileId, item.FileId);
        Assert.EndsWith("raw one.mkv", item.OldFullPath);
        Assert.Equal("First Film.mkv", item.NewBasename);
        Assert.Equal(RenamerStatus.Rename, item.Status);

        var json = JsonSerializer.Serialize(response, JsonSerializerOptions.Web);
        Assert.Contains("\"status\":\"rename\"", json);
        Assert.Contains("\"fileId\":", json);
        Assert.DoesNotContain("\"status\":0", json);
        Assert.DoesNotContain("\"Status\":", json);

        // A same-volume rename makes no temporary name, so a warning here would be wrong. The case with a
        // warning needs two volumes and is in ScanRowPagerTests, which injects a mount table.
        Assert.Contains("\"inFlightPathOverflow\":false", json);
        Assert.Contains("\"inFlightPathOverflowCount\":0", json);
        Assert.False(item.InFlightPathOverflow);
        Assert.Equal(0, response.Summary.InFlightPathOverflowCount);

        var summary = response.Summary;
        Assert.Empty(summary.VolumePairs);
        Assert.Equal(ConfirmLevel.Light, summary.ConfirmLevel);

        await AssertFileUnchangedAsync(db, fileId, before);
    }

    [Fact]
    public async Task PreviewAsync_TwoItemsThatRenderOneName_NumbersTheSecond()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, 2, i => (folderPath, $"raw {i}.mkv", "Same Film"));
        dir.Touch("raw 0.mkv", "first");
        dir.Touch("raw 1.mkv", "second");

        var ext = await BuildExtensionAsync();
        var result = await ext.PreviewAsync(
            new RenamerRequest("video", [.. ids]), db,
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead), default);
        var response = Assert.IsType<Ok<PreviewResponse>>(Unwrap(result)).Value!;

        Assert.Equal(
            [("Same Film.mkv", false), ("Same Film (1).mkv", true)],
            response.Items.Select(i => (i.NewBasename, i.Suffixed)));
    }

    [Fact]
    public async Task PreviewAsync_CoversEveryFileOfAMultiFileEntity()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (folderId, videoId, firstFileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, "/library/films", "part1.mkv", "Two Part Film");
        int secondFileId = await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "part2.mkv");

        var ext = await BuildExtensionAsync();
        var response = await PreviewVideoAsync(ext, db, videoId);
        // Neither file is on disk, so both are skips, and each one is still listed.
        Assert.Equal([firstFileId, secondFileId], response.Items.Select(i => i.FileId).Order());
        Assert.All(response.Items, i => Assert.Equal(RenamerStatus.SkipMissingSource, i.Status));
    }

    [Fact]
    public async Task PreviewAsync_RoutedItem_ReportsTheRoutedDestination_AndMutatesNothing()
    {
        // Preview looks for both ends on disk, and a missing one would be a skip.
        using var srcDir = new TempDir();
        using var destDir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string srcFolder = srcDir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, srcFolder, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(srcDir.Root, "raw.mkv"), "video-bytes");
        var before = await ExecutorTestSeed.ReadFileAsync(db, fileId);

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "Sorted",
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = srcFolder, Dest = Dest.At(destDir.Root, "Sorted"), IsRegex = false,
                },
            ],
        };

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, options, srcFolder, destDir.Root);

        var response = await PreviewVideoAsync(ext, db, videoId);
        var item = Assert.Single(response.Items);

        Assert.Equal(RenamerStatus.Move, item.Status);
        Assert.Equal(Fwd(destDir.Root) + "/Sorted/My Film.mkv", item.NewFullPath);

        await AssertFileUnchangedAsync(db, fileId, before);
    }

    [Fact]
    public async Task PreviewAsync_ACrossVolumeMove_SummarizesItsBytes_AndSerializesCamelCaseStringEnums()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        // The summary reads the real mount table, so the destination must be a second filesystem.
        using var srcDir = new TempDir();
        using var destVolume = new SecondVolume();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        const long SizeBytes = 123_456;
        string srcFolder = srcDir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, srcFolder, "raw.mkv", "My Film", size: SizeBytes);
        File.WriteAllText(Path.Combine(srcDir.Root, "raw.mkv"), "video-bytes");
        var before = await ExecutorTestSeed.ReadFileAsync(db, fileId);

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = srcFolder, Dest = Dest.At(destVolume.Root, "Sorted"), IsRegex = false,
                },
            ],
        };

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, options, srcFolder, destVolume.Root);
        var response = await PreviewVideoAsync(ext, db, videoId);

        var item = Assert.Single(response.Items);
        Assert.Equal(fileId, item.FileId);
        Assert.Equal(RenamerStatus.Move, item.Status);

        var pair = Assert.Single(response.Summary.VolumePairs);
        Assert.Equal(1, pair.Count);
        Assert.Equal(SizeBytes, pair.Bytes);
        Assert.Equal(ConfirmLevel.Standard, response.Summary.ConfirmLevel);

        var json = JsonSerializer.Serialize(response, JsonSerializerOptions.Web);
        Assert.Contains("\"items\":", json);
        Assert.Contains("\"summary\":", json);
        Assert.Contains("\"status\":\"move\"", json);
        Assert.Contains("\"confirmLevel\":\"standard\"", json);
        Assert.Contains("\"volumePairs\":", json);
        Assert.Contains("\"from\":", json);
        Assert.Contains("\"to\":", json);
        Assert.Contains("\"count\":", json);
        Assert.Contains("\"bytes\":", json);

        await AssertFileUnchangedAsync(db, fileId, before);
    }

    [Fact]
    public async Task PreviewAsync_ExcludedItem_AppearsAsSkipExcluded_WithReason_NotSilentlyDropped()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, Fwd(SrcRoot), "raw.mkv", "My Film");
        var before = await ExecutorTestSeed.ReadFileAsync(db, fileId);

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            ExcludePaths = [new ExcludeRule { Pattern = Fwd(SrcRoot), IsRegex = false }],
        };

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options);
        var response = await PreviewVideoAsync(ext, db, videoId);

        var item = Assert.Single(response.Items);
        Assert.Equal(fileId, item.FileId);
        Assert.Equal(RenamerStatus.SkipExcluded, item.Status);
        Assert.NotNull(item.Reason);
        Assert.Contains("Exclude:Path:exact", item.Reason);

        Assert.Empty(response.Summary.VolumePairs);

        var json = JsonSerializer.Serialize(response, JsonSerializerOptions.Web);
        Assert.Contains("\"status\":\"skipExcluded\"", json);

        await AssertFileUnchangedAsync(db, fileId, before);
    }
}
