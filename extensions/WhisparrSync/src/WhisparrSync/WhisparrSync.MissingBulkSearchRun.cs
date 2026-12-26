using System.Diagnostics;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error. A run that sent nothing because Whisparr did not
    // answer or declined throws after the summary is written, so the host records it as failed and
    // the reader is told why. A stop propagates as a cancellation.
    //
    // A search Whisparr took and did not confirm is a failed unit for each scene: a scene reported as
    // done is one Cove knows is being searched for.
    private static async Task RunMissingBulkSearchAsync(
        MissingBulkBatch batch,
        string? checkedAddress,
        IExtensionServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var run = await RunAsSystem
            .RunInSystemScopeAsync(scopes, services => SearchSelectionAsync(batch, checkedAddress, services, ct))
            .ConfigureAwait(false);

        // One command carried every scene, so the units are reported from its one answer.
        if (run.Outcome is not (MissingBulkSearchOutcome.NotStarted
            or MissingBulkSearchOutcome.ScenesNotRead))
        {
            var named = run.Outcome is MissingBulkSearchOutcome.Unconfirmed
                ? JobUnitOutcome.Failed
                : JobUnitOutcome.Succeeded;
            var rest = run.Outcome is MissingBulkSearchOutcome.NotReached or MissingBulkSearchOutcome.Declined
                ? JobUnitOutcome.Failed
                : JobUnitOutcome.Skipped;
            List<string> selected = [.. batch.ProviderSceneIds.Distinct(StringComparer.Ordinal)];
            progress.DeclareUnitCount(selected.Count);
            foreach (var scene in selected)
            {
                using var unit = progress.StartUnit(scene);
                unit.Complete(run.Searched.Contains(scene) ? named : rest);
            }
        }

        var summary = MissingBulkSearch.SummaryOf(run);
        progress.SetSummary(summary);

        if (run.Outcome is MissingBulkSearchOutcome.NotStarted
            or MissingBulkSearchOutcome.ScenesNotRead
            or MissingBulkSearchOutcome.NotReached
            or MissingBulkSearchOutcome.Declined)
        {
            throw new InvalidOperationException(summary);
        }
    }

    // The command names the instance's own scene ids, and the selection carries the provider's, so
    // the entity's catalogue is read once to translate them. One command carries every scene, so each
    // is searched once. A scene the instance holds no row for has no id to name and is counted apart.
    // So is a scene on the exclusion list, which Whisparr would search for and download.
    private static async Task<MissingBulkSearchRun> SearchSelectionAsync(
        MissingBulkBatch batch,
        string? checkedAddress,
        IServiceProvider services,
        CancellationToken ct)
    {
        List<string> selected = [.. batch.ProviderSceneIds.Distinct(StringComparer.Ordinal)];

        if (await services.GetRequiredService<WhisparrTargets>()
                .ResolveForRunAsync(checkedAddress, ct)
                .ConfigureAwait(false) is not { } target)
        {
            return MissingBulkSearchRun.NotStarted(MonitorRefusalKind.NotConfigured);
        }

        if (target.Source is not { } source)
        {
            return MissingBulkSearchRun.NotStarted(target.SourceRefusal);
        }

        var held = await ReadHeldRowsAsync(
                batch.Kind, batch.CoveId, source, target, services, ct)
            .ConfigureAwait(false);
        if (held.Value is not { } rows)
        {
            if (held.Refusal.Kind is MonitorRefusalKind.InstanceHoldsNoSuchEntity)
            {
                return new MissingBulkSearchRun(MissingBulkSearchOutcome.NothingToSearch, [], selected.Count);
            }

            return held.Refusal.Kind is MonitorRefusalKind.AnswerTooLargeToRead
                ? MissingBulkSearchRun.NotStarted(MonitorRefusalKind.AnswerTooLargeToRead)
                : new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []);
        }

        var exclusions = await target.Instance.ReduceExclusionsAsync(selected, ct).ConfigureAwait(false);
        if (exclusions.Value is not { } listed)
        {
            return new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []);
        }

        List<string> known = [.. selected.Where(rows.ContainsKey)];
        List<string> searched = [.. known.Where(providerSceneId => !listed.Contains(providerSceneId))];
        var withoutAnEntry = selected.Count - known.Count;
        var excluded = known.Count - searched.Count;
        if (searched.Count == 0)
        {
            return new MissingBulkSearchRun(
                MissingBulkSearchOutcome.NothingToSearch, [], withoutAnEntry, excluded);
        }

        List<int> named = [.. searched.Select(providerSceneId => rows[providerSceneId].InstanceSceneId).OfType<int>()];
        return await SearchScenesConfirmedAsync(target, named, ct).ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed => new MissingBulkSearchRun(
                MissingBulkSearchOutcome.Searching, searched, withoutAnEntry, excluded),
            SceneSearchOutcome.Unconfirmed => new MissingBulkSearchRun(
                MissingBulkSearchOutcome.Unconfirmed, searched, withoutAnEntry, excluded),
            SceneSearchOutcome.DidNotReach
                => new MissingBulkSearchRun(MissingBulkSearchOutcome.NotReached, []),
            // NoEntry comes from a scene's own row, and this command names only scenes the instance holds.
            SceneSearchOutcome.Declined or SceneSearchOutcome.NoEntry
                => new MissingBulkSearchRun(MissingBulkSearchOutcome.Declined, []),
            _ => throw new UnreachableException(),
        };
    }
}
