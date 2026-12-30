using Renamer.Planner;

namespace Renamer.Execution;

// Moves within one volume need no space and are never counted.
public static class FreeSpaceGuard
{
    // The volumes whose free space is below the bytes to copy plus the headroom. Empty when everything fits.
    public static IReadOnlyList<(string Volume, long Needed, long Available)> Shortfall(
        IEnumerable<(string OldFullPath, string NewFullPath, long SizeBytes)> moves,
        long headroomBytes,
        Func<string, long> availableFreeSpace,
        IReadOnlyCollection<string>? mountPoints = null)
    {
        ArgumentNullException.ThrowIfNull(moves);
        ArgumentNullException.ThrowIfNull(availableFreeSpace);

        var perVolume = moves
            .Where(m => !VolumeClassifier.SameVolume(m.OldFullPath, m.NewFullPath, mountPoints))
            .GroupBy(m => VolumeClassifier.VolumeKey(m.NewFullPath, mountPoints))
            .Select(g => (
                Volume: g.Key,
                Needed: g.Sum(m => m.SizeBytes) + headroomBytes,
                Available: availableFreeSpace(g.Key)));

        return [.. perVolume.Where(v => v.Needed > v.Available)];
    }

    // A drive that cannot be read, such as a network share, counts as having room. The copy itself still fails
    // safely when the disk is full.
    public static long AvailableFreeSpace(string volume)
    {
        try
        {
            return new DriveInfo(volume).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return long.MaxValue;
        }
    }

    // One group per pair of volumes, and one for all moves within a volume. The runner takes the groups one
    // after another and applies its limit to each.
    public static IReadOnlyList<((string SourceRoot, string DestRoot) Pair, IReadOnlyList<T> Items)> PartitionByPair<T>(
        IEnumerable<T> items,
        Func<T, (string OldFullPath, string NewFullPath)> move,
        IReadOnlyCollection<string>? mountPoints = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(move);

        return [.. items
            .GroupBy(item =>
            {
                var (oldFullPath, newFullPath) = move(item);
                return VolumeClassifier.SameVolume(oldFullPath, newFullPath, mountPoints)
                    ? SameVolumePair
                    : (VolumeClassifier.VolumeKey(oldFullPath, mountPoints),
                       VolumeClassifier.VolumeKey(newFullPath, mountPoints));
            })
            .Select(g => (Pair: g.Key, Items: (IReadOnlyList<T>)[.. g]))];
    }

    public static (string SourceRoot, string DestRoot) SameVolumePair => (string.Empty, string.Empty);
}
