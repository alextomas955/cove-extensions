using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class DiskMoverTests
{
    private static readonly CrossVolumeMover Cross = new();

    [Fact]
    public async Task LockedSource_FileShareNone_SkippedNotThrown_SourceIntact()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "needs Windows mandatory locking: FileShare.None does not block a reader on Unix");

        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "data");
        var dest = Path.Combine(dir.Root, "Renamed.mkv");

        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = await DiskMover.MoveAsync(Cross, old, dest, [], default);

            Assert.False(result.Moved);
            Assert.Equal(MoveOutcome.Locked, result.Outcome);
            Assert.NotNull(result.Reason);
        }

        Assert.True(File.Exists(old), "locked source must remain at its old path");
        Assert.False(File.Exists(dest), "no destination must be created when the source is locked");
        Assert.Equal("data", File.ReadAllText(old));
    }

    [Fact]
    public async Task AMoveThatFailsForAnotherReasonThanALock_IsNotReportedAsAFileInUse()
    {
        using var dir = new TempDir();

        var result = await DiskMover.MoveAsync(
            Cross, Path.Combine(dir.Root, "gone.mkv"), Path.Combine(dir.Root, "Renamed.mkv"), [], default);

        Assert.False(result.Moved);
        Assert.StartsWith("the file could not be moved: ", result.Reason);
        Assert.DoesNotContain("in-use", result.Reason);
    }

    [Fact]
    public async Task HappyMove_RealTempDir_OldGoneNewHasContent()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "hello");
        var dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");

        var result = await DiskMover.MoveAsync(Cross, old, dest, [], default);

        Assert.True(result.Moved);
        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.False(File.Exists(old), "old path must no longer exist after a move");
        Assert.True(File.Exists(dest), "new path must exist after a move (parent dir auto-created)");
        Assert.Equal("hello", File.ReadAllText(dest));
    }

    [Fact]
    public async Task DestinationExists_TwoArgMove_NeverOverwrites_Skipped()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "new");
        var dest = dir.Touch("Taken.mkv", "original");

        var result = await DiskMover.MoveAsync(Cross, old, dest, [], default);

        // The IOException does not say why, so the mover looks at the destination, which is there.
        Assert.False(result.Moved);
        Assert.Equal(MoveOutcome.TargetExists, result.Outcome);
        Assert.Equal("original", File.ReadAllText(dest));
        Assert.True(File.Exists(old));
        Assert.Equal("new", File.ReadAllText(old));
    }

    [Fact]
    public async Task ACaseOnlyMove_TakesTheSidecarAlong_AndRollbackPutsBothSpellingsBack()
    {
        using var dir = new TempDir();
        var old = dir.Touch("movie.mkv", "video");
        var dest = Path.Combine(dir.Root, "Movie.mkv");
        var sidecar = new SidecarMove(dir.Touch("movie.srt", "text"), Path.Combine(dir.Root, "Movie.srt"));

        var result = await DiskMover.MoveAsync(Cross, old, dest, [sidecar], default);

        Assert.True(result.Moved);
        Assert.Empty(result.Warnings);
        Assert.Equal(["Movie.mkv", "Movie.srt"], NamesIn(dir));

        Assert.Empty(await DiskMover.RollbackAsync(Cross, old, dest, result.MovedSidecars));
        Assert.Equal(["movie.mkv", "movie.srt"], NamesIn(dir));
    }

    // Listed, because File.Exists answers true for both spellings where case does not matter.
    private static IEnumerable<string?> NamesIn(TempDir dir) =>
        Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal);

    // Only a Unix rename replaces an existing file, so only there can this fail.
    [Fact]
    public async Task MovesToOneNameAtOnce_OneWins_TheOthersKeepTheirFile()
    {
        using var dir = new TempDir();
        const int movers = 4;
        for (int round = 0; round < 200; round++)
        {
            string dest = Path.Combine(dir.Root, $"Same {round}.mkv");
            var sources = Enumerable.Range(0, movers).Select(i => dir.Touch($"{round}-{i}.mkv", $"{i}")).ToArray();
            using var start = new Barrier(movers);
            var results = await Task.WhenAll(sources.Select(source => Task.Run(() =>
            {
                start.SignalAndWait();
                return DiskMover.MoveAsync(Cross, source, dest, [], default);
            })));

            int winner = Assert.Single(Enumerable.Range(0, movers), i => results[i].Moved);
            Assert.Equal($"{winner}", File.ReadAllText(dest));
            foreach (int i in Enumerable.Range(0, movers).Where(i => i != winner))
            {
                Assert.Equal(MoveOutcome.TargetExists, results[i].Outcome);
                Assert.Equal($"{i}", File.ReadAllText(sources[i]));
            }
        }
    }
}
