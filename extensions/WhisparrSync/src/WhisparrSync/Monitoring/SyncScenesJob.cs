using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

// The run links the files in the same job: an owned scene Whisparr holds with no file reads as
// missing. The scenes have no unit of their own, so one unit stands for all the work.
internal sealed class SyncScenesJob(
    SetupRecheck setup, WhisparrTargets targets, SceneAdding adding, BulkLinking linking)
{
    public const string JobId = "sync-scenes";

    internal async Task RunAsync(MonitoredEntity entity, CoreJobProgress progress, CancellationToken ct)
    {
        var checkedAddress = await setup.RequireAsync(progress, ct).ConfigureAwait(false);

        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target)
        {
            throw RunReport.NothingAdded(RefusalKind.NotConfigured, progress);
        }

        var refused = default(Refusal);
        var ending = await RunReport.EndingOfAsync(AddAsync, ct).ConfigureAwait(false);

        // The request that queued the run read the same values, so a refusal here is a change since
        // or a read that did not arrive.
        if (refused.Kind is not RefusalKind.None)
        {
            throw RunReport.NothingAdded(refused, progress);
        }

        if (ending is RunEnding.Reached)
        {
            linking.Take(entity.CoveId, marksListed: false);
            await linking.LinkAsync(entity.Kind, target, progress, ct, adding.Progress).ConfigureAwait(false);
        }

        var summary = adding.SummaryOf(ending, linking, target.Source);
        if (ending is RunEnding.Reached)
        {
            RunReport.ReportLinking(progress, summary.Outcome);
        }

        new RunReport(summary.ToString(), summary.Ending)
        {
            NothingWorked = ending is RunEnding.Reached
                && (adding.Scenes.EveryOneFailed
                    || summary is { NotAddedBecause.Count: > 0, Linked.FilesAttached: 0 }),
        }.End(progress, ct);

        async Task AddAsync()
        {
            await adding.CountAsync(entity.Kind, [entity.CoveId], target, progress, ct).ConfigureAwait(false);
            refused = await adding.AddAsync(entity, target, ct).ConfigureAwait(false);
            await adding.CountWithoutAnIdAsync(entity.Kind, target, ct).ConfigureAwait(false);
        }
    }
}
