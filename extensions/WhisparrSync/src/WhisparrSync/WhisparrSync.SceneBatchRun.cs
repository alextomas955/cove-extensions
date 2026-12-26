using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Cancellation is rethrown after the summary is written, so the host classifies the run as
    // cancelled while the reader is still told what it managed to do. A run whose every scene failed
    // throws for the same reason, behind the cancellation so a stop stays a stop.
    //
    // The run can start long after the request the setup gate let through, so setup is read again.
    private async Task RunSceneBatchAsync(
        SceneBatchVerb verb,
        int[] coveIds,
        CovePrincipal? caller,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        var target = new BatchTarget(checkedAddress);

        // Read on the first scene an add, a monitor or a search reaches, and kept for the rest.
        SceneExclusionReading? exclusions = null;

        // Read on the first scene an exclude reaches, and kept for the rest.
        IReadOnlyDictionary<string, WhisparrHeldCard>? held = null;

        // The choice an add named that the instance no longer has. Each scene's unit carries only its
        // own outcome, so the summary says it once.
        Refusal? goneChoice = null;

        var run = await SceneBatchJob.RunAsync(
                coveIds, scopes, ReachAsync, ActOnOneAsync, progress, ct)
            .ConfigureAwait(false);

        // Set after the last unit, so the host shows this line rather than its own unit tally.
        var summary = SceneBatchJob.SummaryOf(run, verb, goneChoice);
        progress.SetSummary(summary);
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == SceneBatchRunOutcome.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (run.EverySceneFailed)
        {
            throw new InvalidOperationException(summary);
        }

        Task<IReadOnlyList<int>> ReachAsync(
            IServiceProvider services, IReadOnlyList<int> coveIds, CancellationToken reachCt)
            => EntityAuthorization.AllowedOnlyAsync(
                services.GetRequiredService<IAuthorizationService>(),
                caller,
                EntityKinds.Video,
                Permissions.VideosRead,
                coveIds,
                reachCt);

        async Task<SceneBatchActed> ActOnOneAsync(
            IServiceProvider services, int coveId, CancellationToken sceneCt)
        {
            if (await target.OfAsync(services, sceneCt).ConfigureAwait(false) is not { } resolved)
            {
                return SceneRefusalKind.NoInstanceConnected;
            }

            resolved.Unanswered.ThrowIfStopped();

            var whisparr = services.GetRequiredService<WhisparrAccess>();
            var sceneCards = services.GetRequiredService<ILibraryCardIdentityPort>();

            if (verb is SceneBatchVerb.Add or SceneBatchVerb.Monitor or SceneBatchVerb.Search)
            {
                exclusions ??= await ReadSelectionExclusionsAsync(
                    coveIds, resolved, sceneCards, whisparr.Log, sceneCt)
                    .ConfigureAwait(false);
            }

            if (verb is SceneBatchVerb.Exclude)
            {
                held ??= await ReadSelectionHeldAsync(
                    coveIds, resolved, sceneCards, whisparr.Log, sceneCt)
                    .ConfigureAwait(false);
                if (held is null)
                {
                    return SceneRefusalKind.DidNotReachWhisparr;
                }
            }

            // The same verbs the single-scene routes reach, so a selection cannot behave
            // differently from a click. A refusal is answered per scene and the run carries on.
            var acted = verb switch
            {
                SceneBatchVerb.Add => await AddSceneResolvedAsync(
                    coveId, resolved, exclusions, whisparr, sceneCards, scopes, sceneCt)
                    .ConfigureAwait(false),
                SceneBatchVerb.Monitor => await SetSceneMonitoringResolvedAsync(
                    monitored: true,
                    coveId,
                    resolved,
                    exclusions,
                    whisparr,
                    sceneCards,
                    sceneCt).ConfigureAwait(false),
                SceneBatchVerb.Unmonitor => await SetSceneMonitoringResolvedAsync(
                    monitored: false,
                    coveId,
                    resolved,
                    selection: null,
                    whisparr,
                    sceneCards,
                    sceneCt).ConfigureAwait(false),
                SceneBatchVerb.Search => await SearchSceneResolvedAsync(
                    coveId, resolved, exclusions, monitoredOnly: true, whisparr, sceneCards, sceneCt)
                    .ConfigureAwait(false),
                SceneBatchVerb.Exclude => await ExcludeSceneResolvedAsync(
                    coveId, resolved, held, whisparr, sceneCards, sceneCt)
                    .ConfigureAwait(false),
                SceneBatchVerb.RemoveExclusion => await RemoveSceneExclusionResolvedAsync(
                    coveId, resolved, whisparr, sceneCards, sceneCt)
                    .ConfigureAwait(false),
                _ => throw new InvalidOperationException(
                    $"{verb} is not a verb the scene selection carries."),
            };

            goneChoice = GoneChoiceIn(acted) ?? goneChoice;
            return SceneBatchActed.From(verb, acted);
        }
    }

    private static Refusal? GoneChoiceIn(SceneActionResult acted)
        => acted.Refusal switch
        {
            SceneRefusalKind.ChosenQualityProfileGone
                => new Refusal(MonitorRefusalKind.ChosenQualityProfileGone, acted.GoneChoice),
            SceneRefusalKind.ChosenRootFolderGone
                => new Refusal(MonitorRefusalKind.ChosenRootFolderGone, acted.GoneChoice),
            _ => null,
        };
}
