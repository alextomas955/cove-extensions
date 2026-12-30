using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class MoversTests
{
    private const string NeedsUnix = "Unix folder permissions and links decide this; Windows removes its own partial copy";

    // A rename job and an auto-rename can reach one file at the same time. Each would look for its own free name.
    [Fact]
    public async Task AFileThatIsStillBeingCopied_IsRefusedToASecondMove_AndCanMoveAgainAfterwards()
    {
        using var dir = new TempDir();
        string old = Path.Combine(dir.Root, "clip.mkv");
        string first = Path.Combine(dir.Root, "Film.mkv");
        string second = Path.Combine(dir.Root, "Film (1).mkv");
        File.WriteAllText(old, "bytes");
        MoveResult? refused = null;
        var cross = new CrossVolumeMover(async (_, ct) =>
            refused = await Movers.MoveAsync(sameVolume: false, new CrossVolumeMover(), old, second, [], ct));

        var moved = await Movers.MoveAsync(sameVolume: false, cross, old, first, [], default);

        Assert.True(moved.Moved);
        Assert.Empty(moved.Warnings);
        Assert.Equal(MoveOutcome.Locked, refused?.Outcome);
        Assert.Equal("the file is in use: another rename is moving it", refused?.Reason);
        Assert.Equal([first], Directory.GetFiles(dir.Root));

        File.Move(first, old);
        Assert.True((await Movers.MoveAsync(sameVolume: false, new CrossVolumeMover(), old, second, [], default)).Moved);
    }

    [Fact]
    public async Task AFolderCoveMayNotDeleteFrom_RefusesTheMove_AndNothingIsLeftAtTheDestination()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, NeedsUnix);

        using var dir = new TempDir();
        string old = Path.Combine(Directory.CreateDirectory(Path.Combine(dir.Root, "src")).FullName, "clip.mkv");
        File.WriteAllText(old, "bytes");
        string target = Directory.CreateDirectory(Path.Combine(dir.Root, "dst")).FullName;
        SetWritable(Path.GetDirectoryName(old)!, false);
        try
        {
            var result = await Movers.MoveAsync(
                sameVolume: true, new CrossVolumeMover(), old, Path.Combine(target, "Film.mkv"), [], default);

            Assert.Equal(MoveOutcome.PermissionDenied, result.Outcome);
            Assert.StartsWith("permission denied: ", result.Reason);
            Assert.Empty(Directory.GetFileSystemEntries(target));
            Assert.Equal("bytes", File.ReadAllText(old));
        }
        finally
        {
            SetWritable(Path.GetDirectoryName(old)!, true);
        }
    }

    [Fact]
    public async Task ADriveThatLooksLikeTheSameOne_GetsACheckedCopy_AndTheRollbackBringsItBack()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NeedsUnix);
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var dir = new TempDir();
        using var other = new SecondVolume();
        string old = Path.Combine(dir.Root, "clip.mkv");
        File.WriteAllText(old, "bytes");
        string linked = LinkTo(dir, other);
        string target = Path.Combine(linked, "Film.mkv");
        var sidecar = new SidecarMove(Path.Combine(dir.Root, "clip.srt"), Path.Combine(linked, "Film.srt"));
        File.WriteAllText(sidecar.From, "text");
        var copies = new List<string>();
        var cross = new CrossVolumeMover(InFlightCopies.Recorder(copies));

        var result = await Movers.MoveAsync(sameVolume: true, cross, old, target, [sidecar], default);

        Assert.True(result.Moved);
        Assert.Empty(result.Warnings);
        Assert.Equal(2, copies.Count);
        Assert.Equal(
            ["Film.mkv", "Film.srt"],
            Directory.GetFiles(other.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("bytes", File.ReadAllText(target));
        Assert.False(File.Exists(old));

        Assert.Empty(await Movers.RollbackAsync(sameVolume: true, cross, old, target, result.MovedSidecars));
        Assert.Empty(Directory.GetFileSystemEntries(other.Root));
        Assert.Equal("bytes", File.ReadAllText(old));
        Assert.Equal("text", File.ReadAllText(sidecar.From));
    }

    [Fact]
    public async Task ACopyThatFailsOnADriveThatLooksLikeTheSameOne_LeavesNothingThere()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NeedsUnix);
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var dir = new TempDir();
        using var other = new SecondVolume();
        string old = Path.Combine(dir.Root, "clip.mkv");
        File.WriteAllText(old, "bytes");
        var cross = new CrossVolumeMover((_, _) => throw new IOException("No space left on device"));

        var result = await Movers.MoveAsync(
            sameVolume: true, cross, old, Path.Combine(LinkTo(dir, other), "Film.mkv"), [], default);

        Assert.Equal(MoveOutcome.Locked, result.Outcome);
        Assert.Contains("No space left on device", result.Reason);
        Assert.Empty(Directory.GetFileSystemEntries(other.Root));
        Assert.Equal("bytes", File.ReadAllText(old));
    }

    // The volume check compares mount points of the paths as written, so it does not see through a link.
    private static string LinkTo(TempDir dir, SecondVolume other)
        => Directory.CreateSymbolicLink(Path.Combine(dir.Root, "linked"), other.Root).FullName;

    private static void SetWritable(string folder, bool writable)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                folder,
                UnixFileMode.UserRead | UnixFileMode.UserExecute | (writable ? UnixFileMode.UserWrite : 0));
        }
    }
}
