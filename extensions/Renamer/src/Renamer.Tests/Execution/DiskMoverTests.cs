using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class DiskMoverTests
{
    [Fact]
    public void LockedSource_FileShareNone_SkippedNotThrown_SourceIntact()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "needs Windows mandatory locking: FileShare.None does not block a reader on Unix");

        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "data");
        var dest = Path.Combine(dir.Root, "Renamed.mkv");

        // Hold the source open exclusively so File.Move throws IOException (ERROR_SHARING_VIOLATION).
        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = DiskMover.Move(old, dest);

            Assert.False(result.Moved);
            Assert.Equal(MoveOutcome.Locked, result.Outcome);
            Assert.NotNull(result.Reason);
        }

        Assert.True(File.Exists(old), "locked source must remain at its old path");
        Assert.False(File.Exists(dest), "no destination must be created when the source is locked");
        Assert.Equal("data", File.ReadAllText(old));
    }

    [Fact]
    public void AMoveThatFailsForAnotherReasonThanALock_IsNotReportedAsAFileInUse()
    {
        using var dir = new TempDir();

        var result = DiskMover.Move(Path.Combine(dir.Root, "gone.mkv"), Path.Combine(dir.Root, "Renamed.mkv"));

        Assert.False(result.Moved);
        Assert.StartsWith("the file could not be moved: ", result.Reason);
        Assert.DoesNotContain("in-use", result.Reason);
    }

    [Fact]
    public void HappyMove_RealTempDir_OldGoneNewHasContent()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "hello");
        var dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");

        var result = DiskMover.Move(old, dest);

        Assert.True(result.Moved);
        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.False(File.Exists(old), "old path must no longer exist after a move");
        Assert.True(File.Exists(dest), "new path must exist after a move (parent dir auto-created)");
        Assert.Equal("hello", File.ReadAllText(dest));
    }

    [Fact]
    public void DestinationExists_TwoArgMove_NeverOverwrites_Skipped()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "new");
        var dest = dir.Touch("Taken.mkv", "original");

        var result = DiskMover.Move(old, dest);

        // The 2-arg File.Move throws when the destination exists; the helper surfaces a skip. The
        // IOException alone cannot say which cause it met, so the destination decides - and here it is
        // present, which is what separates this case from the locked-source one above.
        Assert.False(result.Moved);
        Assert.Equal(MoveOutcome.TargetExists, result.Outcome);
        Assert.Equal("original", File.ReadAllText(dest));
        Assert.True(File.Exists(old));
        Assert.Equal("new", File.ReadAllText(old));
    }

    // Only a Unix rename replaces an existing file, so only there can this fail.
    [Fact]
    public void MovesToOneNameAtOnce_OneWins_TheOthersKeepTheirFile()
    {
        using var dir = new TempDir();
        const int movers = 4;
        for (int round = 0; round < 200; round++)
        {
            string dest = Path.Combine(dir.Root, $"Same {round}.mkv");
            var sources = Enumerable.Range(0, movers).Select(i => dir.Touch($"{round}-{i}.mkv", $"{i}")).ToArray();
            var results = new MoveResult[movers];
            using var start = new Barrier(movers);
            var threads = Enumerable.Range(0, movers).Select(i => new Thread(() =>
            {
                start.SignalAndWait();
                results[i] = DiskMover.Move(sources[i], dest);
            })).ToArray();
            Array.ForEach(threads, t => t.Start());
            Array.ForEach(threads, t => t.Join());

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
