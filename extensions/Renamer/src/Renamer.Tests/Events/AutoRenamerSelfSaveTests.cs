using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

public sealed class AutoRenamerSelfSaveTests
{
    [Fact]
    public async Task FlagOn_NonConvergingRulePair_ActsOnce_AndNotOnItsOwnEvent()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (libraryFwd, sortedFwd, videoId, fileId) = await SeedOneVideoInLibraryAsync(db, dir);

        var options = new RenamerOptions
        {
            AutoRenamerOnUpdate = true,
            FilenameTemplate = "$title",
            // A subfolder would deepen the path until neither pattern matched, and the loop would end by itself.
            FolderTemplate = "",
            // Each rule matches where the other one puts the file.
            PathDestinations =
            [
                new PathDestinationRule { Pattern = libraryFwd, Dest = Dest.At(sortedFwd), IsRegex = false },
                new PathDestinationRule { Pattern = sortedFwd, Dest = Dest.At(libraryFwd), IsRegex = false },
            ],
        };
        // A destination root must be one of Cove's library paths, or the item is a skip.
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options, bus, libraryFwd, sortedFwd);

        string atSorted = Path.Combine(sortedFwd, "My Film.mkv");
        string atLibrary = Path.Combine(libraryFwd, "My Film.mkv");

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(File.Exists(atSorted), $"the matched rule did not relocate the file to {atSorted}");
        Assert.False(File.Exists(Path.Combine(libraryFwd, "raw.mkv")));
        var (_, pathAfterFirst) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal($"{sortedFwd}/My Film.mkv", pathAfterFirst.Replace('\\', '/'));
        Assert.Single(bus.Published);

        // The second rule would move the file straight back, so only the check for the hook's own save can stop
        // this.
        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(
            File.Exists(atSorted),
            "the file moved on the event its own save raised - the auto-renamer re-entered itself "
                + "instead of ignoring an item it had just saved");
        Assert.False(File.Exists(atLibrary), $"the file bounced back to {atLibrary}");
        var (_, pathAfterReentry) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal($"{sortedFwd}/My Film.mkv", pathAfterReentry.Replace('\\', '/'));
        Assert.True(
            bus.Published.Count == 1,
            "the re-entrant event saved and re-raised again, which is the runaway: "
                + $"{bus.Published.Count} events published where one action happened");

        // A real edit after it must still act, or the hook would be off for this item for good.
        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(
            File.Exists(atLibrary),
            "a genuine later edit was swallowed - the self-save suppression never released, so the "
                + "auto-renamer is now permanently muted for this item");
        Assert.False(File.Exists(atSorted), "the later edit left a copy at the previous destination");
        var (_, pathAfterThird) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal($"{libraryFwd}/My Film.mkv", pathAfterThird.Replace('\\', '/'));
        Assert.Equal(2, bus.Published.Count);
    }

    [Fact]
    public async Task FlagOn_RunRenamesNothing_ReleasesSuppression_SoTheNextEditIsHonoured()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (libraryFwd, sortedFwd, videoId, fileId) = await SeedOneVideoInLibraryAsync(db, dir);

        // Cove holds no row for these files, so the planner sees a free name and only the executor finds it taken.
        // A suffix format without {n} gives the same name every time, so two files stop it.
        string blocker = Path.Combine(sortedFwd, "My Film.mkv");
        string suffixedBlocker = Path.Combine(sortedFwd, "My Film (copy).mkv");
        File.WriteAllText(blocker, "someone else's bytes");
        File.WriteAllText(suffixedBlocker, "and someone else's again");

        var options = new RenamerOptions
        {
            AutoRenamerOnUpdate = true,
            FilenameTemplate = "$title",
            FolderTemplate = "",
            DuplicateSuffixFormat = " (copy)",
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = libraryFwd, Dest = Dest.At(sortedFwd), IsRegex = false,
                },
            ],
        };
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options, bus, libraryFwd, sortedFwd);

        string atLibrary = Path.Combine(libraryFwd, "raw.mkv");

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(File.Exists(atLibrary), "the file left its folder even though the move was refused");
        Assert.Equal("someone else's bytes", File.ReadAllText(blocker));
        Assert.Equal("and someone else's again", File.ReadAllText(suffixedBlocker));
        var (_, pathAfterFirst) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal($"{libraryFwd}/raw.mkv", pathAfterFirst.Replace('\\', '/'));
        Assert.Empty(bus.Published);

        // Free from here on, so only a mark left by the first run could still stop the rename.
        File.Delete(blocker);
        File.Delete(suffixedBlocker);

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(
            File.Exists(blocker),
            "a genuine later edit was swallowed - the run that renamed nothing left its self-save "
                + "suppression armed, so the auto-renamer is muted for this item until something else "
                + "raises an update event for it");
        Assert.False(File.Exists(atLibrary), "the rename left a copy behind at the source");
        var (_, pathAfterSecond) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal($"{sortedFwd}/My Film.mkv", pathAfterSecond.Replace('\\', '/'));
        Assert.Single(bus.Published);
    }

    // The folders are returned with forward slashes, as Cove stores them.
    private static async Task<(string LibraryFwd, string SortedFwd, int VideoId, int FileId)>
        SeedOneVideoInLibraryAsync(DbContext db, TempDir dir)
    {
        string libraryFolder = Path.Combine(dir.Root, "library");
        string sortedFolder = Path.Combine(dir.Root, "sorted");
        Directory.CreateDirectory(libraryFolder);
        Directory.CreateDirectory(sortedFolder);

        string libraryFwd = libraryFolder.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, libraryFwd, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(libraryFolder, "raw.mkv"), "bytes");

        return (libraryFwd, sortedFolder.Replace('\\', '/'), videoId, fileId);
    }
}
