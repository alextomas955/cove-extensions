using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Sidecars;

public sealed class SubtitleOwnerTests
{
    private static readonly RenamerOptions Options = new() { FilenameTemplate = "$title" };

    // Cove lists a subtitle under every video whose name it starts with, in any case.
    [Fact]
    public async Task ARename_LeavesTheSubtitlesOfAVideoWithALongerName()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        string[] all = ["Beach.srt", "beach 2.srt", "Beach 2.en.srt", "Beach.3.srt"];
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, 3, i => i switch
        {
            0 => (folder, "Beach.mp4", "Sand"),
            1 => (folder, "Beach 2.mp4", "Rock"),
            _ => (folder, "Beach.3.mp4", "Dune"),
        });
        await AddCaptionsAsync(db, "Beach.mp4", all);
        await AddCaptionsAsync(db, "Beach 2.mp4", "beach 2.srt", "Beach 2.en.srt");
        await AddCaptionsAsync(db, "Beach.3.mp4", "Beach.3.srt");
        foreach (string name in all.Concat(["Beach.mp4", "Beach 2.mp4", "Beach.3.mp4"]))
        {
            dir.Touch(name, name);
        }

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, Options, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0]], new FakeJobProgress(), default);

        Assert.Equal(
            ["Beach 2.en.srt", "Beach 2.mp4", "Beach.3.mp4", "Beach.3.srt", "Sand.mp4", "Sand.srt", "beach 2.srt"],
            NamesIn(dir));
    }

    [Theory]
    [InlineData("Beach.en.srt", "Sand.en.srt")]
    [InlineData("Beach_en.srt", "Sand_en.srt")]
    [InlineData("Beach (English).srt", "Sand (English).srt")]
    [InlineData("Beach 2.srt", "Sand 2.srt")]
    public async Task ASubtitleNoLongerNameClaims_FollowsItsVideo(string subtitle, string renamed)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, 2, i =>
            i == 0 ? (folder, "Beach.mp4", "Sand") : (folder, "Beach 3.mp4", "Rock"));
        await AddCaptionsAsync(db, "Beach.mp4", subtitle);
        dir.Touch("Beach.mp4");
        dir.Touch("Beach 3.mp4");
        dir.Touch(subtitle);

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, Options, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0]], new FakeJobProgress(), default);

        Assert.Equal(new[] { "Beach 3.mp4", renamed, "Sand.mp4" }.Order(StringComparer.Ordinal), NamesIn(dir));
    }

    private static async Task AddCaptionsAsync(DbContext db, string video, params string[] names)
    {
        int fileId = await db.Set<VideoFile>().Where(f => f.Basename == video).Select(f => f.Id).SingleAsync();
        db.Set<VideoCaption>().AddRange(names.Select(name => new VideoCaption { FileId = fileId, Filename = name }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static IEnumerable<string?> NamesIn(TempDir dir) =>
        Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal);
}
