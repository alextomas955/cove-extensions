using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace Renamer.Planner;

// How strongly the confirmation must warn. The thresholds are here and not in the UI.
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ConfirmLevel
{
    // Only renames on the same drive, or nothing to do.
    Light,

    // Copies to one other drive.
    Standard,

    // Copies many items, many bytes, or to several drives.
    Heavy,
}

// From or To is empty for a path with no root.
public sealed record VolumePairDelta(string From, string To, int Count, long Bytes);

// VolumePairs leaves out moves within one volume.
public sealed record PreviewSummary(
    IReadOnlyList<VolumePairDelta> VolumePairs,
    ConfirmLevel ConfirmLevel,
    int InFlightPathOverflowCount);

public static class BatchPreview
{
    private const int HeavyItemCountThreshold = 50;
    private const long HeavyByteThreshold = 10L << 30;
    private const int HeavyVolumeCountThreshold = 2;

    // A file with no size in sizeByFileId counts as 0 bytes. mountPoints is for tests; without it the real
    // mount table is used.
    public static PreviewSummary Summarize(
        IReadOnlyList<RenamerPlanItem> items,
        IReadOnlyDictionary<int, long> sizeByFileId,
        int fullPathMax,
        IReadOnlyCollection<string>? mountPoints = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(sizeByFileId);

        var acting = items
            .Where(i => i.Status is RenamerStatus.Rename or RenamerStatus.Move)
            .ToList();

        var volumePairs = acting
            .Where(i => !VolumeClassifier.SameVolume(i.OldFullPath, i.NewFullPath, mountPoints))
            .GroupBy(i => (
                From: VolumeClassifier.VolumeKey(i.OldFullPath, mountPoints),
                To: VolumeClassifier.VolumeKey(i.NewFullPath, mountPoints)))
            .Select(g => new VolumePairDelta(
                g.Key.From,
                g.Key.To,
                g.Count(),
                g.Sum(i => sizeByFileId.GetValueOrDefault(i.FileId))))
            .ToList();

        return new PreviewSummary(
            volumePairs,
            ClassifyConfirm(volumePairs),
            InFlightPathOverflowCount: acting.Count(i => InFlightPathOverflows(i, fullPathMax, mountPoints)));
    }

    // A cross-drive move first copies to a name PathOps.InFlightSuffixLength characters longer, which can
    // pass the path limit when the final name does not.
    internal static bool InFlightPathOverflows(
        RenamerPlanItem item,
        int fullPathMax,
        IReadOnlyCollection<string>? mountPoints = null)
    {
        ArgumentNullException.ThrowIfNull(item);

        return item.Status is RenamerStatus.Rename or RenamerStatus.Move
            && !VolumeClassifier.SameVolume(item.OldFullPath, item.NewFullPath, mountPoints)
            && item.NewFullPath.Length + PathOps.InFlightSuffixLength > fullPathMax;
    }

    private static ConfirmLevel ClassifyConfirm(List<VolumePairDelta> volumePairs)
    {
        if (volumePairs.Count == 0)
        {
            return ConfirmLevel.Light;
        }

        int distinctDestinations = volumePairs.Select(p => p.To).Distinct().Count();
        bool heavy =
            volumePairs.Sum(p => p.Count) >= HeavyItemCountThreshold
            || volumePairs.Sum(p => p.Bytes) >= HeavyByteThreshold
            || distinctDestinations >= HeavyVolumeCountThreshold;

        return heavy ? ConfirmLevel.Heavy : ConfirmLevel.Standard;
    }
}
