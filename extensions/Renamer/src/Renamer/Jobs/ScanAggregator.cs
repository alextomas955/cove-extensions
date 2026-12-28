using Renamer.Contracts;
using Renamer.Planner;

namespace Renamer.Jobs;

// Holds counters only. A collection that grows with the number of items would grow with the library.
public sealed class ScanAggregator
{
    private static readonly RenamerStatus[] Statuses = Enum.GetValues<RenamerStatus>();

    private readonly Dictionary<RenamerFileKind, int[]> _filesByStatus = [];

    public int TotalFiles => _filesByStatus.Values.Sum(counts => counts.Sum());

    public void Fold(RenamerPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (!_filesByStatus.TryGetValue(plan.Kind, out var counts))
        {
            counts = new int[Statuses.Length];
            _filesByStatus[plan.Kind] = counts;
        }

        foreach (var item in plan.Items)
        {
            counts[(int)item.Status]++;
        }
    }

    // In a fixed order, so that two scans of an unchanged library store the same text.
    public ScanSummary ToSummary(string runId, string? ownerKey) => new(
        ScanSummary.CurrentSchemaVersion,
        runId,
        ownerKey,
        [.. _filesByStatus
            .OrderBy(kv => kv.Key)
            .Select(kv => new ScanKindSummary(
                kv.Key, [.. Statuses.Select(s => new ScanStatusCount(s, kv.Value[(int)s]))]))]);
}
