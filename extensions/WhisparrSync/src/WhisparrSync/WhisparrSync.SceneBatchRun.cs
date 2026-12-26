using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private sealed class SceneSelectionJob(
        SetupRecheck setup,
        SelectionRun selection,
        WhisparrAccess whisparr,
        LibraryCardIdentityPort sceneCards,
        IServiceProvider services)
    {
        private bool _cancelledBehindASearch;

        internal async Task RunAsync(SceneBatch batch, CoreJobProgress progress, CancellationToken ct)
        {
            var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (refused is not null)
            {
                throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
            }

            var target = new BatchTarget(checkedAddress);

            // Read on the first scene an add, a monitor or a search reaches, and kept for the rest.
            SceneExclusionReading? exclusions = null;

            // Read on the first scene an exclude reaches, and kept for the rest.
            IReadOnlyDictionary<string, WhisparrHeldCard>? held = null;

            // The chosen profile an add named that the instance no longer has. Each scene's unit carries
            // only its own outcome, so the summary says it once.
            string? goneQualityProfile = null;

            var alreadyInThatState = 0;
            var unconfirmed = 0;

            var counts = await selection.RunAsync(
                    new Selection<SceneBatchActed>
                    {
                        Ids = batch.CoveIds,
                        EntityKind = EntityKinds.Video,
                        ReadPermission = Permissions.VideosRead,
                        Caller = batch.Caller,
                        Act = ActOnOneAsync,
                        Unreached = SceneRefusalKind.CallerMayNotReachThisScene,
                        Settle = Settle,
                    },
                    progress,
                    ct)
                .ConfigureAwait(false);
            var run = new SceneBatchRun(counts, alreadyInThatState, unconfirmed)
            {
                CancelledBehindASearch = _cancelledBehindASearch,
            };

            new RunReport(SceneBatchJob.SummaryOf(run, batch.Verb, goneQualityProfile), counts.Ending)
            {
                NothingWorked = run.EverySceneFailed,
            }.End(progress, ct);

            JobUnitOutcome Settle(SceneBatchActed acted)
            {
                if (acted.SearchUnconfirmed)
                {
                    unconfirmed++;
                    return JobUnitOutcome.Failed;
                }

                var (outcome, already) = SceneBatchJob.OutcomeOf(acted.Refusal);
                alreadyInThatState += already ? 1 : 0;
                return outcome;
            }

            async Task<SceneBatchActed?> ActOnOneAsync(int coveId, CancellationToken sceneCt)
            {
                if (await target.OfAsync(services, sceneCt).ConfigureAwait(false) is not { } resolved)
                {
                    return SceneRefusalKind.NoInstanceConnected;
                }

                resolved.Unanswered.ThrowIfStopped();

                if (batch.Verb is SceneBatchVerb.Add or SceneBatchVerb.Monitor or SceneBatchVerb.Search)
                {
                    exclusions ??= await ReadSelectionExclusionsAsync(
                        batch.CoveIds, resolved, sceneCards, whisparr.Log, sceneCt)
                        .ConfigureAwait(false);
                }

                if (batch.Verb is SceneBatchVerb.Exclude)
                {
                    held ??= await ReadSelectionHeldAsync(
                        batch.CoveIds, resolved, sceneCards, whisparr.Log, sceneCt)
                        .ConfigureAwait(false);
                    if (held is null)
                    {
                        return SceneRefusalKind.DidNotReachWhisparr;
                    }
                }

                var acted = await SendAsync(batch.Verb, coveId, resolved, exclusions, held, sceneCt)
                    .ConfigureAwait(false);

                goneQualityProfile = acted.GoneQualityProfile ?? goneQualityProfile;
                return SceneBatchActed.From(batch.Verb, acted);
            }
        }

        private async Task<SceneActionResult> SearchAsync(
            int coveId, MonitoringTarget target, SceneExclusionReading? exclusions, CancellationToken ct)
        {
            try
            {
                return await SearchSceneResolvedAsync(
                    coveId, target, exclusions, monitoredOnly: true, whisparr, sceneCards, ct).ConfigureAwait(false);
            }
            catch (SearchCancelledException)
            {
                _cancelledBehindASearch = true;
                throw;
            }
        }

        // The same verbs the single-scene routes reach, so a selection cannot behave differently from a
        // click. A refusal is answered per scene and the run carries on.
        private Task<SceneActionResult> SendAsync(
            SceneBatchVerb verb,
            int coveId,
            MonitoringTarget target,
            SceneExclusionReading? exclusions,
            IReadOnlyDictionary<string, WhisparrHeldCard>? held,
            CancellationToken ct)
            => verb switch
            {
                SceneBatchVerb.Add => AddSceneResolvedAsync(
                    coveId,
                    target,
                    exclusions,
                    whisparr,
                    sceneCards,
                    services.GetRequiredService<IExtensionServiceScopeFactory>(),
                    ct),
                SceneBatchVerb.Monitor => SetSceneMonitoringResolvedAsync(
                    monitored: true, coveId, target, exclusions, whisparr, sceneCards, ct),
                SceneBatchVerb.Unmonitor => SetSceneMonitoringResolvedAsync(
                    monitored: false, coveId, target, selection: null, whisparr, sceneCards, ct),
                SceneBatchVerb.Search => SearchAsync(coveId, target, exclusions, ct),
                SceneBatchVerb.Exclude => ExcludeSceneResolvedAsync(
                    coveId, target, held, whisparr, sceneCards, ct),
                SceneBatchVerb.RemoveExclusion => RemoveSceneExclusionResolvedAsync(
                    coveId, target, whisparr, sceneCards, ct),
                _ => throw new InvalidOperationException(
                    $"{verb} is not a verb the scene selection carries."),
            };
    }
}
