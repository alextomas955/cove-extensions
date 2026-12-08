using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Jobs;

/// <summary>Which catalogue one whole-entity marking run is about.</summary>
/// <remarks>Carries the narrowing, never the scenes, so the run does not grow with the catalogue.</remarks>
public sealed record MissingMonitorAllBatch(
    WhisparrEntityKind Kind, int CoveId, string? TitleSearch, string? Filters);

/// <summary>The whole-catalogue marking job's id and the run over the narrowed set.</summary>
/// <remarks>
/// The set is derived once when the run starts, from the instance's catalogue the derivation
/// already holds.
/// </remarks>
public static class MissingMonitorAllJob
{
    public const string JobId = "missing-monitor-all";

    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error.
    // A set that could not be derived whole marks nothing, and the run reports why. Marking part of
    // it would report a completed run over a set that was never whole, and under an unread
    // exclusion list the set carries the scenes the reader excluded.
    // A stop classifies as cancelled, not failed: what was already marked is in the instance's
    // catalogue and there is nothing to undo.
    internal static Task<MissingBulkRun> RunAsync(
        MissingMonitorAllBatch batch,
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken,
            Task<Func<string, CancellationToken, Task<WhisparrResponse?>>?>> aiming,
        Func<IServiceProvider, MissingMonitorAllBatch, CancellationToken,
            Task<IReadOnlyList<string>?>> readScenes,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);
        ArgumentNullException.ThrowIfNull(readScenes);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await aiming(services, ct).ConfigureAwait(false) is not { } mark)
            {
                return MissingBulkJob.Untaken;
            }

            return await MarkAsync(
                () => readScenes(services, batch, ct), mark, ct).ConfigureAwait(false);
        });
    }

    private static async Task<MissingBulkRun> MarkAsync(
        Func<Task<IReadOnlyList<string>?>> readScenes,
        Func<string, CancellationToken, Task<WhisparrResponse?>> mark,
        CancellationToken ct)
    {
        var tally = new MissingBulkTally();

        try
        {
            if (await readScenes().ConfigureAwait(false) is not { } providerSceneIds)
            {
                return tally.StoppedAs(MissingBulkRunOutcome.ScenesNotRead);
            }

            foreach (var providerSceneId in providerSceneIds.Distinct(StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                await tally.OfferAsync(providerSceneId, mark, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return tally.StoppedAs(MissingBulkRunOutcome.Cancelled);
        }

        return tally.Finished();
    }
}
