using System.Data.Common;
using System.Text;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
            NamesIn(dir.Root));
    }

    // A Cove scan does not remove the row of the other video's subtitle, because the renamed file did not change.
    [Fact]
    public async Task ASecondRename_StillLeavesTheSubtitleOfTheOtherVideo_AndTakesItsOwn()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, 2, i =>
            i == 0 ? (folder, "Beach.mp4", "Sand") : (folder, "Beach 2.mp4", "Rock"));
        await AddCaptionsAsync(db, "Beach.mp4", "beach.srt", "Beach 2.srt");
        await AddCaptionsAsync(db, "Beach 2.mp4", "Beach 2.srt");
        foreach (string name in new[] { "Beach.mp4", "beach.srt", "Beach 2.mp4", "Beach 2.srt" })
        {
            dir.Touch(name);
        }

        foreach (string folderTemplate in new[] { "", "Sorted" })
        {
            var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
                db, new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = folderTemplate }, folder);
            await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0]], new FakeJobProgress(), default);
        }

        Assert.Equal(["Beach 2.mp4", "Beach 2.srt"], NamesIn(dir.Root));
        Assert.Equal(["Sand.mp4", "Sand.srt"], NamesIn(Path.Combine(dir.Root, "Sorted")));
    }

    // The database of Cove changes only the letters a to z when it ignores case, and .NET changes them all.
    [Theory]
    [InlineData("Caf\u00e9s", "Beach")]
    [InlineData("Media", "Caf\u00e9")]
    public async Task ANameWithAnAccent_StillHasItsOwnerFound(string folderName, string stem)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        Assert.Equal(
            [$"{stem} 2.mp4", $"{stem} 2.srt", "Sand.mp4", "Sand.srt"],
            await RenameBesideAnotherVideoAsync(dir, db, folderName, stem, stem + " 2.mp4"));
    }

    // A video row can have an extension that Cove does not scan for, such as one that came from Stash.
    [Fact]
    public async Task AnOwnerWithAnExtensionThatCoveDoesNotScan_KeepsItsSubtitle()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        Assert.Equal(
            ["Beach 2.srt", "Beach 2.ts", "Sand.mp4", "Sand.srt"],
            await RenameBesideAnotherVideoAsync(dir, db, "Media", "Beach", "Beach 2.ts"));
    }

    // Renamer once left a subtitle under its old name when only the case differed, and Cove still lists it.
    [Theory]
    [InlineData(null, new[] { "Sand.mp4", "beach.srt" })]
    [InlineData("Beach.mp4", new[] { "Sand.mp4" })]
    public async Task ASubtitleWithAnotherName_MovesWithItsVideoUnlessAnotherVideoOwnsIt(
        string? otherVideo, string[] moved)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, otherVideo is null ? 1 : 2, i =>
            i == 0 ? (folder, "Sand.mp4", "Sand") : (folder, otherVideo!, "Rock"));
        await AddCaptionsAsync(db, "Sand.mp4", "beach.srt");
        dir.Touch("Sand.mp4");
        dir.Touch("beach.srt");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = "Sorted" }, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0]], new FakeJobProgress(), default);

        Assert.Equal(moved, NamesIn(Path.Combine(dir.Root, "Sorted")));
    }

    // A subtitle stays when its new name is taken, and its video then has another name than the subtitle.
    [Theory]
    [InlineData("Sand.mp4")]
    [InlineData("Beach.mp4")]
    public async Task ASubtitleThatStayedWhenItsVideoWasRenamed_DoesNotGoWithAnotherVideo(string video)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, 2, i =>
            i == 0 ? (folder, video, "Sand") : (folder, "Rock.mp4", "Rock"));
        await AddCaptionsAsync(db, video, "Beach 2.srt");
        await AddCaptionsAsync(db, "Rock.mp4", "Beach 2.srt");
        foreach (string name in new[] { video, "Rock.mp4", "Beach 2.srt" })
        {
            dir.Touch(name);
        }

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = "Sorted" }, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0]], new FakeJobProgress(), default);

        Assert.Equal(["Beach 2.srt", "Rock.mp4"], NamesIn(dir.Root));
        Assert.Equal(["Sand.mp4"], NamesIn(Path.Combine(dir.Root, "Sorted")));
    }

    // Cove also lists it under "Bea", and lists "Beach.en.srt" there until it reads a renamed "Bea" again.
    [Theory]
    [InlineData("Bea.mp4", "Beach (English).srt")]
    [InlineData("Rock.mp4", "Beach.en.srt")]
    public async Task ASubtitleNamedLikeTheVideo_GoesWithItAlsoWhenAnotherVideoListsIt(
        string otherVideo, string subtitle)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, 2, i =>
            i == 0 ? (folder, "Beach.mp4", "Sand") : (folder, otherVideo, "Rock"));
        await AddCaptionsAsync(db, "Beach.mp4", subtitle);
        await AddCaptionsAsync(db, otherVideo, subtitle);
        foreach (string name in new[] { "Beach.mp4", otherVideo, subtitle })
        {
            dir.Touch(name);
        }

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = "Sorted" }, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0]], new FakeJobProgress(), default);

        Assert.Equal([otherVideo], NamesIn(dir.Root));
    }

    [Fact]
    public async Task TwoSubtitlesThatWouldGetOneName_TheOneNamedLikeTheVideoGetsIt()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "Sand.mp4", "Beach");
        await AddCaptionsAsync(db, "Sand.mp4", "Beach.srt", "Sand.srt");
        dir.Touch("Sand.mp4");
        dir.Touch("Beach.srt", "other");
        dir.Touch("Sand.srt", "own");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { FilenameTemplate = "$title", FolderTemplate = "Sorted" }, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        Assert.Equal(["Beach.srt"], NamesIn(dir.Root));
        Assert.Equal("own", await File.ReadAllTextAsync(Path.Combine(dir.Root, "Sorted", "Beach.srt")));
        var listed = await db.Set<VideoCaption>().AsNoTracking().OrderBy(c => c.Id).Select(c => c.Filename).ToListAsync();
        Assert.Equal(["Beach.srt", "Beach.srt"], listed);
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

        Assert.Equal(new[] { "Beach 3.mp4", renamed, "Sand.mp4" }.Order(StringComparer.Ordinal), NamesIn(dir.Root));
    }

    [Fact]
    public async Task TheSearchForTheOwnerOfASubtitle_DoesNotReadTheWholeFolder()
    {
        using var dir = new TempDir();
        var plans = new QueryPlans();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(plans);
        string folder = dir.Root.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "Beach.mp4", "Sand");
        await AddCaptionsAsync(db, "Beach.mp4", "Beach.en.srt");
        dir.Touch("Beach.mp4");
        dir.Touch("Beach.en.srt");
        // Cove makes this index in a migration, which the test database does not run.
        await db.Database.ExecuteSqlRawAsync("""CREATE INDEX "IX_files_Path_upper" ON "files" (upper("Path"))""");
        plans.Steps.Clear();

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, Options, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        Assert.Equal(["Sand.en.srt", "Sand.mp4"], NamesIn(dir.Root));
        string[] readsAllFiles = ["SCAN f", "SEARCH f USING INDEX IX_files_ParentFolderId_Basename (ParentFolderId=?)"];
        Assert.NotEmpty(plans.Steps);
        Assert.DoesNotContain(plans.Steps, readsAllFiles.Contains);
    }

    // Postgres refuses text that ends in the middle of a character, and SQLite does not.
    [Fact]
    public async Task ASubtitleNameWithAnEmoji_SendsOnlyWholeCharactersToTheDatabase()
    {
        using var dir = new TempDir();
        var plans = new QueryPlans();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(plans);
        string folder = dir.Root.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "Beach.mp4", "Sand");
        await AddCaptionsAsync(db, "Beach.mp4", "Beach \U0001F600.srt");
        dir.Touch("Beach.mp4");
        dir.Touch("Beach \U0001F600.srt");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, Options, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        Assert.Equal(["Sand \U0001F600.srt", "Sand.mp4"], NamesIn(dir.Root));
        Assert.Contains(plans.Texts, text => text.Contains("\U0001F600", StringComparison.Ordinal));
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        Assert.All(plans.Texts, text => strict.GetByteCount(text));
    }

    private sealed class QueryPlans : DbCommandInterceptor
    {
        public List<string> Texts { get; } = [];

        public List<string> Steps { get; } = [];

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Texts.AddRange(command.Parameters.Cast<DbParameter>().Select(p => p.Value).OfType<string>());
            string sql = command.CommandText;
            command.CommandText = "EXPLAIN QUERY PLAN " + sql;
            await using (var plan = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await plan.ReadAsync(cancellationToken))
                {
                    Steps.Add(plan.GetString(plan.GetOrdinal("detail")));
                }
            }

            command.CommandText = sql;
            return result;
        }
    }

    private static async Task<IEnumerable<string?>> RenameBesideAnotherVideoAsync(
        TempDir dir, DbContext db, string folderName, string stem, string otherVideo)
    {
        string folder = $"{dir.Root}/{folderName}".Replace('\\', '/');
        Directory.CreateDirectory(folder);
        var ids = await ExecutorTestSeed.SeedVideosAsync(db, 2, i =>
            i == 0 ? (folder, stem + ".mp4", "Sand") : (folder, otherVideo, "Rock"));
        await AddCaptionsAsync(db, stem + ".mp4", $"{stem}.srt", $"{stem} 2.srt");
        foreach (string name in new[] { $"{stem}.mp4", $"{stem}.srt", otherVideo, $"{stem} 2.srt" })
        {
            dir.Touch($"{folderName}/{name}");
        }

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, Options, folder);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [ids[0]], new FakeJobProgress(), default);
        return NamesIn(folder);
    }

    private static async Task AddCaptionsAsync(DbContext db, string video, params string[] names)
    {
        int fileId = await db.Set<VideoFile>().Where(f => f.Basename == video).Select(f => f.Id).SingleAsync();
        db.Set<VideoCaption>().AddRange(names.Select(name => new VideoCaption { FileId = fileId, Filename = name }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static IEnumerable<string?> NamesIn(string folder) =>
        Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal);
}
