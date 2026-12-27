using System.Runtime.CompilerServices;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Jobs;

// Reads one page of the dry run and plans only the items it needs. mountPoints is for tests; without it the
// real mount table is used.
public sealed class ScanRowPager(
    RenamerPlanner planner, IRenamerDataPort port, IReadOnlyCollection<string>? mountPoints = null)
{
    public const int DefaultTake = 100;

    public const int MaxTake = 500;

    // A narrow filter can pass over many items for each row it finds. At this limit the request ends and says so
    // (ScanRowsPage.BudgetExhausted), or it could plan the whole library.
    public const int MaxEntitiesPerRequest = 500;

    public async Task<ScanRowsPage> PageAsync(
        IReadOnlyList<RenamerFileKind> readableKinds, ScanCursor? cursor, int take, ScanRowFilter filter,
        RenamerOptions options, RouteLookups lookups, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(readableKinds);

        int pageSize = take <= 0 ? DefaultTake : Math.Min(take, MaxTake);
        string? needle = NormalizeQuery(filter.Query);

        // The order the scan uses.
        var order = readableKinds.Distinct().OrderBy(k => k).ToList();

        if (StartOf(order, cursor) is not { } start)
        {
            return new ScanRowsPage([], null, 0, false);
        }

        var rows = new List<ScanRow>(Math.Min(pageSize, DefaultTake));
        int examined = 0;

        await foreach (var (kind, id, entity) in WalkAsync(order, start.Index, start.AfterEntityId, ct))
        {
            ct.ThrowIfCancellationRequested();

            if (entity is not null)
            {
                var plan = await planner.PlanLoadedEntity(entity, options, lookups, ct);
                rows.AddRange(plan.Items
                    .Select(item => ToRow(kind, plan.EntityId, item, options))
                    .Where(row => Passes(row, filter.Bucket, needle)));
            }

            examined++;

            // Only between items: the cursor names an item, so all of its files must be on one page. A page can
            // therefore be longer than asked for.
            if (rows.Count >= pageSize)
            {
                return new ScanRowsPage(rows, new ScanCursor(kind, id), examined, false);
            }

            if (examined >= MaxEntitiesPerRequest)
            {
                return new ScanRowsPage(rows, new ScanCursor(kind, id), examined, true);
            }
        }

        return new ScanRowsPage(rows, null, examined, false);
    }

    private const int IdBatchSize = IRenamerDataPort.LoadChunkSize;

    // A cursor for a kind the caller may not read continues at the start of the next one they may. Null when there is
    // none.
    private static (int Index, int AfterEntityId)? StartOf(List<RenamerFileKind> order, ScanCursor? cursor)
    {
        if (cursor is null)
        {
            return (0, 0);
        }

        int index = order.FindIndex(k => k >= cursor.Kind);
        if (index < 0)
        {
            return null;
        }

        return (index, order[index] == cursor.Kind ? cursor.AfterEntityId : 0);
    }

    // The entity is null when the id loaded none. Nothing is read ahead of the caller, who must count every id it
    // gets toward MaxEntitiesPerRequest.
    private async IAsyncEnumerable<(RenamerFileKind Kind, int Id, RenamerEntity? Entity)> WalkAsync(
        List<RenamerFileKind> order, int startIndex, int startAfter,
        [EnumeratorCancellation] CancellationToken ct)
    {
        int walked = 0;
        for (int i = startIndex; i < order.Count; i++)
        {
            var kind = order[i];
            int after = i == startIndex ? startAfter : 0;

            while (true)
            {
                int idBatch = Math.Min(IdBatchSize, MaxEntitiesPerRequest - walked);
                var ids = await port.LoadEntityIdPageAsync(kind, after, idBatch, ct);
                if (ids.Count == 0)
                {
                    break;
                }

                var loaded = await port.LoadEntitiesAsync(kind, ids, ct);
                var byId = loaded.ToDictionary(e => e.EntityId);

                foreach (var id in ids)
                {
                    yield return (kind, id, byId.GetValueOrDefault(id));
                    after = id;
                    walked++;
                }

                if (ids.Count < idBatch)
                {
                    break;
                }
            }
        }
    }

    private ScanRow ToRow(RenamerFileKind kind, int entityId, RenamerPlanItem item, RenamerOptions options)
        => ScanRow.From(
            kind, entityId, item,
            BatchPreview.InFlightPathOverflows(item, options.FullPathMax, mountPoints));

    private static bool Passes(ScanRow row, ScanBucketKind? bucket, string? needle)
        => (bucket is not { } wanted || row.Bucket == wanted) && Matches(row, needle);

    // Null means no filter.
    internal static string? NormalizeQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        return query.Trim().ToLowerInvariant();
    }

    internal static bool Matches(ScanRow row, string? needle)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (needle is null)
        {
            return true;
        }

        string haystack =
            $"{row.OldFullPath}\n{row.NewFullPath}\n{PathOps.BasenameOf(row.NewFullPath)}\n{PathOps.DirOf(row.NewFullPath)}";
        return haystack.ToLowerInvariant().Contains(needle, StringComparison.Ordinal);
    }
}

public readonly record struct ScanRowFilter(string? Query, ScanBucketKind? Bucket);
