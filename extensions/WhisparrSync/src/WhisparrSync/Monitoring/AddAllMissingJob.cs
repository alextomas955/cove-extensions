using System.Globalization;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// Resolved when the run starts, not when it was enqueued: the instance can change the profile and
// the root at any time.
internal sealed record AddAllMissingAiming(
    MetadataSource Source,
    Func<string, CancellationToken, Task<WhisparrResponse?>> Register,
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
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<AddAllMissingAiming?>> aiming,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await aiming(services, ct).ConfigureAwait(false) is not { } aimed)
            {
                return Untaken;
            }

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
            return "No video here has an ID from the metadata source your Whisparr uses.";
        }

        var ending = run.Outcome == AddAllMissingRunOutcome.Cancelled ? ", then stopped" : string.Empty;
        var scenes = run.Registered == 1 ? "scene" : "scenes";
        var counts = string.Create(
            CultureInfo.InvariantCulture,
            $"{run.Registered} {scenes} added to Whisparr, {run.AlreadyHeld} already there{ending}.");

        return run.Refused == 0
            ? counts
            : counts + string.Create(CultureInfo.InvariantCulture, $" Whisparr refused {run.Refused}.");
    }

    private static AddAllMissingRun Untaken { get; } =
        new(AddAllMissingRunOutcome.NothingToRegister, 0, 0, 0);
}
