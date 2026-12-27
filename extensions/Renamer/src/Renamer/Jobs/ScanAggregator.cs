using Renamer.Contracts;
using Renamer.Planner;

namespace Renamer.Jobs;

// Folds a whole-library dry run one entity at a time into the bounded ScanSummary the scan persists.
//
// The class exists to keep the scan's memory and its stored value independent of library size: it holds
// per-kind counters, never a per-file or per-entity collection. Any collection that grows with the
// number of folded entities breaks that guarantee.
public sealed class ScanAggregator
{
    private static readonly RenamerStatus[] Statuses = Enum.GetValues<RenamerStatus>();

    private readonly Dictionary<RenamerFileKind, int[]> _filesByStatus = [];

    public int TotalFiles => _filesByStatus.Values.Sum(counts => counts.Sum());

    // Folds one entity's plan into the aggregate. Every item is counted under its status.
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

    // Materialises what the scan persists. Kinds are emitted in RenamerFileKind order and statuses in
    // RenamerStatus declaration order, so two scans of an unchanged library produce the same string.
    public ScanSummary ToSummary(string runId, string? ownerKey) => new(
        ScanSummary.CurrentSchemaVersion,
        runId,
        ownerKey,
        [.. _filesByStatus
            .OrderBy(kv => kv.Key)
            .Select(kv => new ScanKindSummary(
                kv.Key, [.. Statuses.Select(s => new ScanStatusCount(s, kv.Value[(int)s]))]))]);
}
