using System.Security.Cryptography;
using Renamer.Execution;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.CrossVolume;

public sealed class CrossVolumeMoverTests
{
    [Fact]
    public async Task HappyMove_RealTempDir_DestHasContent_SourceGone_NoInFlightCopy()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "hello bytes");
        var dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        var minted = new List<string>();
        var mover = new CrossVolumeMover(InFlightCopies.Recorder(minted));

        var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

        Assert.True(result.Moved);
        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.True(File.Exists(dest), "dest must exist after a verified promote (parent dir auto-created)");
        Assert.Equal("hello bytes", File.ReadAllText(dest));
        Assert.False(File.Exists(old), "source must be deleted only AFTER the verified promote");
        InFlightCopies.AssertAllRemoved(minted, "the promoted in-flight copy must not also remain at its minted name");
        Assert.Equal(new[] { dest }, Directory.GetFiles(Path.GetDirectoryName(dest)!));
    }

    [Fact]
    public async Task DestExists_NoClobber_PreservedAndSourceSurvives()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "new bytes");
        var dest = dir.Touch("Taken.mkv", "original");
        var mover = new CrossVolumeMover();

        var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

        Assert.False(result.Moved);
        Assert.Equal(MoveOutcome.TargetExists, result.Outcome);
        Assert.Equal("original", File.ReadAllText(dest));
        Assert.True(File.Exists(old));
        Assert.Equal("new bytes", File.ReadAllText(old));
        Assert.Equal(new[] { dest, old }.Order(), Directory.GetFiles(dir.Root).Order());
    }

    [Fact]
    public async Task FinalNameTakenAfterThePreCheck_TargetExists_RacingWritersFilePreserved()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "payload");
        var dest = Path.Combine(dir.Root, "Taken.mkv");
        var minted = new List<string>();

        // The destination is free at the first check and taken before the promote. The seam after the copy is the
        // only point between the two.
        var mover = new CrossVolumeMover((inFlight, _) =>
        {
            minted.Add(inFlight);
            File.WriteAllText(dest, "the racing writer's file");
            return Task.CompletedTask;
        });

        var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

        Assert.False(result.Moved);
        Assert.Equal(MoveOutcome.TargetExists, result.Outcome);
        Assert.Equal("the racing writer's file", File.ReadAllText(dest));
        Assert.Equal("payload", File.ReadAllText(old));
        InFlightCopies.AssertAllRemoved(minted, "the unpromotable in-flight copy must be removed after a lost race");
    }

    [Theory]
    [MemberData(nameof(VerifyDefeatingCorruptions))]
    public async Task ACorruptedInFlightCopy_VerifyFailed_SourceSurvives_DestDeleted(
        string corruption, Action<string> corrupt)
    {
        using var dir = new TempDir();
        const string original = "the real bytes that must survive a torn write";
        var old = dir.Touch("clip.mkv", original);
        var dest = Path.Combine(dir.Root, "moved", "clip.mkv");
        var minted = new List<string>();

        // The seam also gives the test the random name of the copy.
        var mover = new CrossVolumeMover((inFlight, _) =>
        {
            minted.Add(inFlight);
            corrupt(inFlight);
            return Task.CompletedTask;
        });

        var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

        Assert.False(result.Moved);
        Assert.Equal(MoveOutcome.VerifyFailed, result.Outcome);
        Assert.True(File.Exists(old), $"source MUST survive a {corruption} verify failure");
        Assert.Equal(original, File.ReadAllText(old));
        Assert.False(File.Exists(dest), "the suspect destination must be deleted");
        InFlightCopies.AssertAllRemoved(minted, "the rejected in-flight copy must be removed after a verify failure");
    }

    public static TheoryData<string, Action<string>> VerifyDefeatingCorruptions() => new()
    {
        // Same length, other bytes.
        {
            "size-equal-hash-differs",
            path =>
            {
                var bytes = File.ReadAllBytes(path);
                Array.Fill(bytes, (byte)'Z');
                File.WriteAllBytes(path, bytes);
            }
        },

        {
            "truncated-dest",
            path =>
            {
                var bytes = File.ReadAllBytes(path);
                Assert.True(bytes.Length > 4, "test fixture must be longer than the truncation point");
                File.WriteAllBytes(path, bytes[..4]);
            }
        },
    };

    [Fact]
    public async Task AMoveThatFailsForAnotherReasonThanALock_IsNotReportedAsAFileInUse()
    {
        using var dir = new TempDir();

        var result = await new CrossVolumeMover().MoveAsync(
            Path.Combine(dir.Root, "gone.mkv"), Path.Combine(dir.Root, "Renamed.mkv"), sidecars: null,
            CancellationToken.None);

        Assert.False(result.Moved);
        Assert.StartsWith("the file could not be moved: ", result.Reason);
        Assert.DoesNotContain("in-use", result.Reason);
    }

    [Fact]
    public async Task LockedSource_Skipped_NotThrown_SourceIntact()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "data");
        var dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        var mover = new CrossVolumeMover();

        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

            Assert.False(result.Moved);
            Assert.Equal(MoveOutcome.Locked, result.Outcome);
            Assert.NotNull(result.Reason);
        }

        Assert.True(File.Exists(old), "locked source must remain at its old path");
        Assert.Equal("data", File.ReadAllText(old));
        Assert.False(File.Exists(dest), "no destination must be created when the source is locked");
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(dest)!));
    }

    [Fact]
    public async Task SourceDeleteRefusedAfterPromote_ReportsMoved_AndNamesTheStrandedSource()
    {
        using var dir = new TempDir();
        string source = Directory.CreateDirectory(Path.Combine(dir.Root, "src")).FullName;
        var old = Path.Combine(source, "clip.mkv");
        File.WriteAllText(old, "data");
        var dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        FileStream? windowsLock = null;
        var mover = new CrossVolumeMover((_, _) =>
        {
            // Windows refuses to delete a file opened without FileShare.Delete, and Unix refuses in a folder that
            // is not writable. Only after the copy, because the mover checks the folder first.
            if (OperatingSystem.IsWindows())
            {
                windowsLock = new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            else
            {
                SetWritable(source, false);
            }

            return Task.CompletedTask;
        });

        try
        {
            var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

            // The file is verified at its destination. A skip would leave the row naming the source, and the next run
            // would copy it again.
            Assert.True(result.Moved);
            Assert.Equal(MoveOutcome.Moved, result.Outcome);
            Assert.Contains(result.Warnings, w => w.Contains(old, StringComparison.Ordinal));

            Assert.True(File.Exists(dest), "the promoted destination must survive a refused source delete");
            Assert.Equal("data", File.ReadAllText(dest));
            Assert.True(File.Exists(old), "the source could not be deleted, so it is still there");
        }
        finally
        {
            windowsLock?.Dispose();
            SetWritable(source, true);
        }
    }

    [Fact]
    public async Task ASourceFolderCoveMayNotDeleteFrom_IsRefusedBeforeTheCopy()
    {
        Assert.SkipWhen(
            OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, "needs Unix folder permissions");

        using var dir = new TempDir();
        string source = Directory.CreateDirectory(Path.Combine(dir.Root, "src")).FullName;
        var old = Path.Combine(source, "clip.mkv");
        File.WriteAllText(old, "data");
        var dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        SetWritable(source, false);
        try
        {
            var result = await new CrossVolumeMover().MoveAsync(old, dest, sidecars: null, CancellationToken.None);

            Assert.Equal(MoveOutcome.PermissionDenied, result.Outcome);
            Assert.Contains(source, result.Reason);
            Assert.False(Directory.Exists(Path.GetDirectoryName(dest)), "nothing may be made at the destination");
            Assert.Equal("data", File.ReadAllText(old));
        }
        finally
        {
            SetWritable(source, true);
        }
    }

    [Fact]
    public async Task ASourceThatChangesDuringTheCopy_StaysWhereItIs_AndIsReportedAsInUse()
    {
        using var dir = new TempDir();
        string old = dir.Touch("clip.mkv", "first half");
        string dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        string? copy = null;
        var mover = new CrossVolumeMover(async (inFlight, ct) =>
        {
            copy = inFlight;
            await File.AppendAllTextAsync(old, ", second half", ct);
        });

        var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

        Assert.Equal(MoveOutcome.Locked, result.Outcome);
        Assert.Contains("changed it during the copy", result.Reason);
        Assert.Equal("first half, second half", File.ReadAllText(old));
        Assert.NotNull(copy);
        Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(dest)!));
    }

    // Larger than what is written to the drive in one go.
    private static string TouchLargeFile(TempDir dir, out byte[] hash)
    {
        string path = Path.Combine(dir.Root, "large.mkv");
        var block = new byte[1 << 20];
        var random = new Random(1);
        using (var file = File.Create(path))
        {
            for (int i = 0; i < 200; i++)
            {
                random.NextBytes(block);
                file.Write(block);
            }

            file.Write(block, 0, 123);
        }

        using var read = File.OpenRead(path);
        hash = SHA256.HashData(read);
        return path;
    }

    [Fact]
    public async Task ALargeFile_IsCopiedByteForByte_AndEveryPartIsReported()
    {
        using var dir = new TempDir();
        string old = TouchLargeFile(dir, out byte[] hash);
        long size = new FileInfo(old).Length;
        string dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        var parts = new List<long>();
        var readAgain = new List<long>();
        var mover = new CrossVolumeMover { Copied = parts.Add, Checked = readAgain.Add };

        var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

        Assert.True(result.Moved, result.Reason);
        Assert.False(File.Exists(old));
        using var copy = File.OpenRead(dest);
        Assert.Equal(hash, SHA256.HashData(copy));
        Assert.Equal(size, parts.Sum());
        Assert.Equal(size, readAgain.Sum());
        Assert.True(parts.Count > 100);
    }

    [Fact]
    public async Task ALargeCopyThatIsCancelled_LeavesTheSource_AndNoCopy()
    {
        using var dir = new TempDir();
        string old = TouchLargeFile(dir, out _);
        string dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        using var cts = new CancellationTokenSource();
        long copied = 0;
        // Just after a part went to the drive, so that its write is still running.
        var mover = new CrossVolumeMover
        {
            Copied = bytes =>
            {
                copied += bytes;
                if (copied > 65 << 20)
                {
                    cts.Cancel();
                }
            },
        };

        var result = await mover.MoveAsync(old, dest, sidecars: null, cts.Token);

        Assert.Equal(MoveOutcome.Cancelled, result.Outcome);
        Assert.True(File.Exists(old));
        Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(dest)!));
    }

    // Cove's scan reads a file again when its modified time differs from the stored one, and auto-rename acts on
    // that.
    [Fact]
    public async Task TheCopyKeepsTheModifiedTimeAndTheUnixPermissions()
    {
        using var dir = new TempDir();
        string old = dir.Touch("clip.mkv", "data");
        string oldSubtitle = dir.Touch("clip.srt", "text");
        var written = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
        foreach (string file in new[] { old, oldSubtitle })
        {
            File.SetLastWriteTimeUtc(file, written);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file, mode);
            }
        }

        string dest = Path.Combine(dir.Root, "sub", "Renamed.mkv");
        string destSubtitle = Path.Combine(dir.Root, "sub", "Renamed.srt");
        var result = await new CrossVolumeMover().MoveAsync(
            old, dest, [new SidecarMove(oldSubtitle, destSubtitle)], CancellationToken.None);

        Assert.True(result.Moved);
        Assert.Empty(result.Warnings);
        foreach (string file in new[] { dest, destSubtitle })
        {
            Assert.Equal(written, File.GetLastWriteTimeUtc(file));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(mode, File.GetUnixFileMode(file));
            }
        }
    }

    private static void SetWritable(string folder, bool writable)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                folder,
                UnixFileMode.UserRead | UnixFileMode.UserExecute | (writable ? UnixFileMode.UserWrite : 0));
        }
    }

    [Fact]
    public async Task SidecarSkipNotClobber_PrimaryMoves_ExistingSidecarTargetUntouched()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "primary bytes");
        var dest = Path.Combine(dir.Root, "moved", "clip.mkv");

        var freeFrom = dir.Touch("clip.en.srt", "free sidecar");
        var freeTo = Path.Combine(dir.Root, "moved", "clip.en.srt");
        var takenFrom = dir.Touch("clip.fr.srt", "taken sidecar source");
        var takenTo = dir.Touch("moved/clip.fr.srt", "pre-existing sidecar");

        var sidecars = new List<SidecarMove>
        {
            new(freeFrom, freeTo),
            new(takenFrom, takenTo),
        };
        var mover = new CrossVolumeMover();

        var result = await mover.MoveAsync(old, dest, sidecars, CancellationToken.None);

        Assert.True(result.Moved);
        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.Equal("primary bytes", File.ReadAllText(dest));
        Assert.False(File.Exists(old));

        Assert.Contains(result.MovedSidecars, s => s.From == freeFrom && s.To == freeTo);
        Assert.Equal("free sidecar", File.ReadAllText(freeTo));
        Assert.False(File.Exists(freeFrom));

        Assert.Equal("pre-existing sidecar", File.ReadAllText(takenTo));
        Assert.True(File.Exists(takenFrom), "a skipped sidecar's source must be left in place");
        Assert.DoesNotContain(result.MovedSidecars, s => s.From == takenFrom);
        Assert.Contains(result.Warnings, w => w.Contains(takenTo));
    }

    [Fact]
    public async Task CancelledToken_ClassifiedSkip_NotThrown_SourceIntact_NoInFlightCopy()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "the bytes that must survive a cancel");
        var dest = Path.Combine(dir.Root, "moved", "clip.mkv");
        var mover = new CrossVolumeMover();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await mover.MoveAsync(old, dest, sidecars: null, cts.Token);

        Assert.False(result.Moved);
        Assert.Equal(MoveOutcome.Cancelled, result.Outcome);
        Assert.NotNull(result.Reason);
        Assert.True(File.Exists(old), "a cancelled move must leave the source untouched");
        Assert.Equal("the bytes that must survive a cancel", File.ReadAllText(old));
        Assert.False(File.Exists(dest), "no destination must be promoted on a cancel");
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(dest)!));
    }

    [Fact]
    public async Task CrashOrphanedInFlightCopy_LeftInPlace_NeverPromoted_FreshVerifiedFinalProduced()
    {
        using var dir = new TempDir();
        var old = dir.Touch("clip.mkv", "the genuine bytes");
        var dest = Path.Combine(dir.Root, "moved", "clip.mkv");

        // Left by a run that crashed.
        const string orphanContent = "ORPHANED UNVERIFIED BYTES - must never be promoted";
        var orphan = dest + ".rnm0cf1c5d4";
        Directory.CreateDirectory(Path.GetDirectoryName(orphan)!);
        File.WriteAllText(orphan, orphanContent);

        var minted = new List<string>();
        var mover = new CrossVolumeMover(InFlightCopies.Recorder(minted));
        var result = await mover.MoveAsync(old, dest, sidecars: null, CancellationToken.None);

        Assert.True(result.Moved);
        Assert.Equal(MoveOutcome.Moved, result.Outcome);
        Assert.Equal("the genuine bytes", File.ReadAllText(dest));
        Assert.False(File.Exists(old));
        // The mover deletes only what it created.
        Assert.DoesNotContain(orphan, minted);
        Assert.True(File.Exists(orphan), "an orphan the mover did not create must be left alone");
        Assert.Equal(orphanContent, File.ReadAllText(orphan));
    }

    [Fact]
    public async Task TwoMovesToTheSameFinalPath_MintDifferentInFlightNames_OfTheLengthThePlannerBudgets()
    {
        using var dir = new TempDir();
        var dest = Path.Combine(dir.Root, "moved", "clip.mkv");
        var minted = new List<string>();
        var mover = new CrossVolumeMover(InFlightCopies.Recorder(minted));

        for (int i = 0; i < 2; i++)
        {
            var src = dir.Touch($"clip{i}.mkv", $"bytes {i}");
            var result = await mover.MoveAsync(src, dest, sidecars: null, CancellationToken.None);
            Assert.True(result.Moved);
            // With the name taken the second attempt would stop before it copies.
            File.Delete(dest);
        }

        // Different names of one length. A name that can be guessed is not safe.
        Assert.Equal(2, minted.Count);
        Assert.Distinct(minted);
        foreach (var path in minted)
        {
            // In the same directory, so the promote is an atomic rename.
            Assert.StartsWith(dest, path, StringComparison.Ordinal);
            // Written out, because the constant is the sum the code itself uses.
            Assert.Equal(12, path.Length - dest.Length);
            Assert.Equal(Path.GetDirectoryName(dest), Path.GetDirectoryName(path));
        }
    }

    // The mover deletes only paths it made in the same call. The planted files have the shape of such a path.

    private const string UserContent = "a user's own file, valid data the mover has no claim on";

    [Fact]
    public async Task UserFileInDestinationDirectory_SurvivesASuccessfulMove_Intact()
    {
        using var dir = new TempDir();
        var src = dir.Touch("clip.mkv", "the bytes being moved");
        var dest = Path.Combine(dir.Root, "moved", "Renamed.mkv");

        var plantedOnTarget = dir.Touch("moved/Renamed.mkv.rnm0cf1c5d4", UserContent);
        var plantedElsewhere = dir.Touch("moved/Holiday.mkv.rnmc15381a0", UserContent);

        var minted = new List<string>();
        var mover = new CrossVolumeMover(InFlightCopies.Recorder(minted));

        var result = await mover.MoveAsync(src, dest, sidecars: null, CancellationToken.None);

        Assert.True(result.Moved);
        Assert.Equal("the bytes being moved", File.ReadAllText(dest));

        AssertUserFilesIntact(plantedOnTarget, plantedElsewhere);
        AssertOnlyMintedPathsWereRemoved(minted, plantedOnTarget, plantedElsewhere);
    }

    [Fact]
    public async Task UserFileInDestinationDirectory_SurvivesAVerifyFailure_WhileOnlyTheMintedCopyIsRemoved()
    {
        using var dir = new TempDir();
        const string original = "the bytes that must survive a failed verify";
        var src = dir.Touch("clip.mkv", original);
        var dest = Path.Combine(dir.Root, "moved", "Renamed.mkv");

        var plantedOnTarget = dir.Touch("moved/Renamed.mkv.rnm0cf1c5d4", UserContent);
        var plantedElsewhere = dir.Touch("moved/Holiday.mkv.rnmc15381a0", UserContent);

        // The failed verify is the path that deletes.
        var minted = new List<string>();
        var mover = new CrossVolumeMover((inFlight, _) =>
        {
            minted.Add(inFlight);
            var bytes = File.ReadAllBytes(inFlight);
            bytes[0] ^= 0xFF;
            File.WriteAllBytes(inFlight, bytes);
            return Task.CompletedTask;
        });

        var result = await mover.MoveAsync(src, dest, sidecars: null, CancellationToken.None);

        Assert.False(result.Moved);
        Assert.Equal(MoveOutcome.VerifyFailed, result.Outcome);
        Assert.True(File.Exists(src), "the source must survive a failed verify");
        Assert.Equal(original, File.ReadAllText(src));
        Assert.False(File.Exists(dest), "the suspect destination must not be promoted");

        AssertUserFilesIntact(plantedOnTarget, plantedElsewhere);
        AssertOnlyMintedPathsWereRemoved(minted, plantedOnTarget, plantedElsewhere);
    }

    private static void AssertUserFilesIntact(params string[] planted)
    {
        foreach (var path in planted)
        {
            Assert.True(File.Exists(path), $"the mover deleted a file it did not create: {path}");
            Assert.Equal(UserContent, File.ReadAllText(path));
        }
    }

    private static void AssertOnlyMintedPathsWereRemoved(List<string> minted, params string[] planted)
    {
        Assert.NotEmpty(minted);
        foreach (var path in minted)
        {
            Assert.DoesNotContain(path, planted);
            Assert.False(File.Exists(path), $"the in-flight copy the mover minted must be gone: {path}");
        }
    }
}
