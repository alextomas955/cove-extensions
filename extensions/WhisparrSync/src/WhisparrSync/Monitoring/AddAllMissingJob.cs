using System.Diagnostics;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Monitoring;

// Resolved when the run starts, not when it was enqueued: the instance can change the profile and
// the root at any time.
internal sealed record AddAllMissingAiming(
    MetadataSource Source,
    Func<string, CancellationToken, Task<SceneRegistration>> Register,
    Func<CancellationToken, Task> RefreshCatalogue);

/// <summary>The add-all-missing job's id and the scene loop one entity's run goes through.</summary>
public static class AddAllMissingJob
{
    public const string JobId = "add-all-missing";

    // Runs as System: the job carries no principal, and Cove's per-principal filters answer an
    // anonymous reader with zero rows and no error, so an entity holding scenes would read as empty.
    internal static Task<AddAllMissingRun> RunAsync(
        WhisparrEntityKind kind,
        int coveId,
        IExtensionServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<AddAllMissingAiming>> aiming,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var aimed = await aiming(services, ct).ConfigureAwait(false);
            return await AddAllMissingPlanner.RunAsync(
                services.GetRequiredService<EntitySceneIdentityPort>()
                    .SceneIdentitiesFor(kind, coveId, aimed.Source, ct),
                aimed.Register,
                aimed.RefreshCatalogue,
                ct).ConfigureAwait(false);
        });
    }

    // Counts, never a list of scenes: the sentence must not grow with the entity.
    internal static string SummaryOf(AddAllMissingRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Outcome == AddAllMissingRunOutcome.NothingToRegister)
        {
            return "Nothing was added. No video has an ID from the metadata source Whisparr uses.";
        }

        return SummaryCounts.Outcome(
            "added",
            CountedNoun.Scene,
            run.Registered,
            run.Outcome switch
            {
                AddAllMissingRunOutcome.Cancelled => RunEnding.Cancelled,
                AddAllMissingRunOutcome.StoppedAnswering => RunEnding.StoppedAnswering,
                AddAllMissingRunOutcome.Completed or AddAllMissingRunOutcome.NothingToRegister => RunEnding.Reached,
                _ => throw new UnreachableException(),
            },
            (run.AlreadyHeld, "already in Whisparr"),
            (run.Excluded, "excluded in Whisparr"),
            (run.Refused, SummaryCounts.RefusedByWhisparr),
            (run.Unanswered, SummaryCounts.NotConfirmed));
    }
}
