using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;

namespace WhisparrSync.Missing;

/// <summary>Which catalogue one whole-entity marking run is about, and which way it marks.</summary>
/// <remarks>Carries the narrowing, never the scenes, so the run does not grow with the catalogue.</remarks>
public sealed record MissingMonitorAllBatch(
    WhisparrEntityKind Kind,
    int CoveId,
    string? TitleSearch,
    string? Filters,
    MissingBulkVerb Verb = MissingBulkVerb.Monitor);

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
            Task<Func<string, CancellationToken, Task<SceneRegistration>>?>> aiming,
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

            IReadOnlyList<string>? providerSceneIds;
            try
            {
                providerSceneIds = await readScenes(services, batch, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new MissingBulkRun(MissingBulkRunOutcome.Cancelled, 0, 0, 0);
            }

            return providerSceneIds is null
                ? new MissingBulkRun(MissingBulkRunOutcome.ScenesNotRead, 0, 0, 0)
                : await MissingBulkJob.MarkAsync(providerSceneIds, mark, ct).ConfigureAwait(false);
        });
    }
}
