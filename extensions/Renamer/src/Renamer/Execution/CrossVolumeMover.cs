using System.IO.Hashing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Renamer.Planner;

namespace Renamer.Execution;

// A File.Move to another volume copies without checking and can leave both files behind. This copies,
// verifies and only then deletes.
public sealed partial class CrossVolumeMover
{
    private const int BufferSize = 1 << 20;

    /// <summary>Called with the bytes of each part that was copied.</summary>
    internal Action<long>? Copied { get; init; }

    /// <summary>Called with the bytes of each part of a copy that was read again to check it.</summary>
    internal Action<long>? Checked { get; init; }

    // For tests, called on the finished copy before it is verified. Null in production.
    private readonly Func<string, CancellationToken, Task>? _postCopyFaultForTests;

    public CrossVolumeMover()
        : this(null)
    {
    }

    public CrossVolumeMover(Func<string, CancellationToken, Task>? postCopyFaultForTests)
    {
        _postCopyFaultForTests = postCopyFaultForTests;
    }

    // Never throws, also not when cancelled. A source that could not be deleted after the copy took its place
    // still counts as Moved, with a warning.
    public async Task<MoveResult> MoveAsync(
        string oldFull,
        string newFull,
        IReadOnlyList<SidecarMove>? sidecars,
        CancellationToken ct)
    {
        var primary = await CopyVerifyPromoteDeleteAsync(oldFull, newFull, ct).ConfigureAwait(false);
        if (!primary.Ok)
        {
            return new MoveResult(false, primary.Outcome, [], [], primary.Reason);
        }

        var moved = new List<SidecarMove>();
        var warnings = new List<string>();
        if (primary.Warning is not null)
        {
            warnings.Add(primary.Warning);
        }

        if (sidecars is not null)
        {
            foreach (var sc in sidecars)
            {
                await MoveSidecarAsync(sc, moved, warnings, ct).ConfigureAwait(false);
            }
        }

        return new MoveResult(true, MoveOutcome.Moved, moved, warnings, null);
    }

    internal async Task MoveSidecarAsync(
        SidecarMove sc, List<SidecarMove> moved, List<string> warnings, CancellationToken ct)
    {
        if (File.Exists(sc.To))
        {
            warnings.Add($"the sidecar file stayed behind, because {sc.To} already exists");
            return;
        }

        var scResult = await CopyVerifyPromoteDeleteAsync(sc.From, sc.To, ct).ConfigureAwait(false);
        if (!scResult.Ok)
        {
            warnings.Add(
                $"the sidecar file {sc.From} could not be moved to {sc.To} and stayed behind: {scResult.Reason}");
            return;
        }

        if (scResult.Warning is null)
        {
            moved.Add(sc);
        }
        else
        {
            // Not in moved: its source is still in place, so a rollback has nothing to put back.
            warnings.Add(scResult.Warning);
        }
    }

    // Never throws; the warnings say what could not be restored. Takes no token, because a rollback that stops
    // half way leaves a file that no row names.
    public async Task<IReadOnlyList<string>> RollbackAsync(
        string oldFull,
        string newFull,
        IReadOnlyList<SidecarMove> movedSidecars)
    {
        var warnings = new List<string>();

        for (int i = movedSidecars.Count - 1; i >= 0; i--)
        {
            var sc = movedSidecars[i];
            await SafeCopyBackAsync(sc.To, sc.From, warnings).ConfigureAwait(false);
        }

        await SafeCopyBackAsync(newFull, oldFull, warnings).ConfigureAwait(false);
        return warnings;
    }

    // The order survives a crash at any point: flush the copy to the disk, read it back and compare, rename it
    // within its folder, delete the source last.
    private async Task<(bool Ok, MoveOutcome Outcome, string? Reason, string? Warning)> CopyVerifyPromoteDeleteAsync(
        string srcFull,
        string finalFull,
        CancellationToken ct)
    {
        if (File.Exists(finalFull))
        {
            return (false, MoveOutcome.TargetExists, $"{finalFull} already exists and was not overwritten", null);
        }

        // Every delete below is of this path, which this call made up, so no other file can be deleted.
        var inFlightFull = MintInFlightPath(finalFull);

        try
        {
            ThrowIfUndeletable(srcFull);
            Movers.EnsureParentDir(inFlightFull);

            var sourceBefore = SizeAndTimeOf(srcFull);
            var (srcSize, srcHash) = await CopyAndHashAsync(srcFull, inFlightFull, ct).ConfigureAwait(false);

            if (_postCopyFaultForTests is not null)
            {
                await _postCopyFaultForTests(inFlightFull, ct).ConfigureAwait(false);
            }

            var (dstSize, dstHash) = await HashFileAsync(inFlightFull, ct).ConfigureAwait(false);
            bool verified = dstSize == srcSize && dstHash.AsSpan().SequenceEqual(srcHash);
            if (!verified)
            {
                TryDelete(inFlightFull);
                return (false, MoveOutcome.VerifyFailed,
                    "the copy is not the same as the original: its size or its content differs", null);
            }

            if (SizeAndTimeOf(srcFull) != sourceBefore)
            {
                TryDelete(inFlightFull);
                return (false, MoveOutcome.Locked,
                    "the file is in use: another program changed it during the copy", null);
            }

            CopyTimeAndMode(srcFull, inFlightFull);

            try
            {
                Movers.MoveNoClobber(inFlightFull, finalFull);
            }
            catch (IOException ex)
            {
                TryDelete(inFlightFull);
                // A taken name and a locked copy raise the same IOException.
                return File.Exists(finalFull)
                    ? (false, MoveOutcome.TargetExists,
                        $"another file took the name during the copy and was not overwritten: {ex.Message}", null)
                    : (false, MoveOutcome.Locked,
                        $"the finished copy could not get its final name, because it is in use: {ex.Message}", null);
            }

            // The file has moved from here on, whatever happens to the source. Reporting a failure would make
            // the next run copy it again under another name.
            try
            {
                File.Delete(srcFull);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (true, MoveOutcome.Moved, null,
                    $"moved, but the source could not be removed and is still there: {srcFull}: {ex.Message}");
            }

            return (true, MoveOutcome.Moved, null, null);
        }
        catch (OperationCanceledException)
        {
            TryDelete(inFlightFull);
            return (false, MoveOutcome.Cancelled, "cancelled", null);
        }
        catch (IOException ex)
        {
            TryDelete(inFlightFull);
            // A file here belongs to someone else. This copy has not been renamed yet.
            return File.Exists(finalFull)
                ? (false, MoveOutcome.TargetExists,
                    $"another file already has the name and was not overwritten: {ex.Message}", null)
                : (false, MoveOutcome.Locked, $"the file could not be moved: {ex.Message}", null);
        }
        catch (UnauthorizedAccessException ex)
        {
            TryDelete(inFlightFull);
            return (false, MoveOutcome.PermissionDenied, $"permission denied: {ex.Message}", null);
        }
    }

    // Unix has no lock that keeps another program from writing while the file is copied, and on Windows the lock
    // ends with the copy.
    private static (long Size, DateTime Written) SizeAndTimeOf(string path)
    {
        var file = new FileInfo(path);
        return (file.Length, file.LastWriteTimeUtc);
    }

    // Cove's scan takes a file with another modified time for a changed one, and auto-rename would then rename
    // it again after an undo.
    private static void CopyTimeAndMode(string from, string to)
    {
        try
        {
            File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(from));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(to, File.GetUnixFileMode(from));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A drive without Unix owners, such as exFAT, refuses this. The content is copied and checked.
        }
    }

    // Unix deletes a file by writing to its folder. Asked before the copy, because a source that stays behind
    // is a second copy of the file. Windows has no such question, and there the warning says it.
    private static void ThrowIfUndeletable(string path)
    {
        const int writeAndSearch = 3;
        const int accessDenied = 13;
        const int readOnlyFileSystem = 30;

        string folder = Path.GetDirectoryName(path)!;
        if (!OperatingSystem.IsWindows()
            && Access(folder, writeAndSearch) != 0
            && Marshal.GetLastPInvokeError() is accessDenied or readOnlyFileSystem)
        {
            throw new UnauthorizedAccessException($"Cove may not delete files from '{folder}'.");
        }
    }

    [LibraryImport("libc", EntryPoint = "access", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Access(string path, int mode);

    // In the destination folder, so that the last step is a rename within one folder. The random part keeps a
    // copy left by a crash from ever being taken for this one. The planner allows for the length of this part.
    private static string MintInFlightPath(string finalFull) =>
        finalFull
        + PathOps.InFlightMarker
        + RandomNumberGenerator.GetHexString(PathOps.InFlightRandomChars, lowercase: true);

    // Hashes while it copies, so that the source is read once. Reads the next part while the last one is written,
    // so that both drives work at the same time.
    private async Task<(long Size, byte[] Hash)> CopyAndHashAsync(
        string srcNative,
        string inFlightNative,
        CancellationToken ct)
    {
        // Through the system's cache, Windows writes most of a large file only at the end, and the source drive
        // stands still meanwhile. On Linux and macOS this option waits for the file's record on every write.
        var writeThrough = OperatingSystem.IsWindows() ? FileOptions.WriteThrough : FileOptions.None;

        using var src = File.OpenHandle(
            srcNative, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous);
        using var dst = File.OpenHandle(
            inFlightNative, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            FileOptions.Asynchronous | writeThrough, preallocationSize: RandomAccess.GetLength(src));

        var hash = new XxHash3();
        long total = 0;
        var part = new byte[BufferSize];
        var nextPart = new byte[BufferSize];
        var write = Task.CompletedTask;
        try
        {
            int read;
            while ((read = await RandomAccess.ReadAsync(src, part, total, ct).ConfigureAwait(false)) > 0)
            {
                hash.Append(part.AsSpan(0, read));
                await write.ConfigureAwait(false);
                write = RandomAccess.WriteAsync(dst, part.AsMemory(0, read), total, ct).AsTask();
                total += read;
                Copied?.Invoke(read);
                (part, nextPart) = (nextPart, part);
            }

            await write.ConfigureAwait(false);
        }
        finally
        {
            // A copy that failed is deleted, and Windows refuses that while a write still holds the file.
            await write.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        // Without this fsync a power loss after the source is deleted could lose the file. The check after it can
        // still read from the system's cache, so it finds a bad copy and not a bad disk.
        RandomAccess.FlushToDisk(dst);
        return (total, hash.GetCurrentHash());
    }

    private async Task<(long Size, byte[] Hash)> HashFileAsync(string native, CancellationToken ct)
    {
        var hash = new XxHash3();
        await using var s = new FileStream(
            native, FileMode.Open, FileAccess.Read, FileShare.Read,
            BufferSize, FileOptions.Asynchronous);

        var buffer = new byte[BufferSize];
        long total = 0;
        int read;
        while ((read = await s.ReadAsync(buffer.AsMemory(0, BufferSize), ct).ConfigureAwait(false)) > 0)
        {
            hash.Append(buffer.AsSpan(0, read));
            total += read;
            Checked?.Invoke(read);
        }

        return (total, hash.GetCurrentHash());
    }

    internal async Task SafeCopyBackAsync(string from, string to, List<string> warnings)
    {
        try
        {
            if (!File.Exists(from))
            {
                warnings.Add($"{from} could not be put back, because it is not there any more");
                return;
            }
            if (File.Exists(to))
            {
                warnings.Add($"{from} could not be put back, because another file is at {to} now");
                return;
            }

            var result = await CopyVerifyPromoteDeleteAsync(from, to, CancellationToken.None).ConfigureAwait(false);
            if (!result.Ok)
            {
                warnings.Add($"{from} could not be moved back to {to}: {result.Reason}");
            }
            else if (result.Warning is not null)
            {
                warnings.Add($"{from} was moved back to {to}, but {result.Warning}");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            warnings.Add($"{from} could not be moved back to {to}: {ex.Message}");
        }
    }

    // Only ever pass a path from MintInFlightPath.
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The leftover copy is never renamed to a real name, so it does no harm.
        }
    }
}
