using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// Resolved when the run starts, not when it was enqueued: the instance can change the profile and
// the root at any time.
internal sealed record AddAllMissingAiming(
    MetadataSource Source,
    Func<string, CancellationToken, Task<SceneRegistration>> Register,
    Func<CancellationToken, Task> RefreshCatalogue)
{
    // Reached from the route and again when the run starts, minutes apart. The values it reads are
    // the instance's own and may change in between, so both paths resolve through this one method.
    internal static async Task<Resolved<AddAllMissingAiming>> ResolveAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        HeldEntityReader entities,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return target.SourceRefusal;
        }

        var reading = await entities.ReadAsync(kind, coveId, target, ct)
            .ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return reading.Refusal;
        }

        // Composed once for the run rather than once per scene. The agreement is cached per library
        // root, but a per-scene composition would still repeat the counts for every scene in a page.
        var defaults = await readDefaults(ct).ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return defaults.Refusal;
        }

        var registrar = new SceneRegistrar(target);
        return new AddAllMissingAiming(
            source,
            async (foreignId, registerCt) =>
            {
                target.Unanswered.ThrowIfStopped();
                return (await registrar.AddOwnedAsync(foreignId, composeWith, folder: null, registerCt)
                    .ConfigureAwait(false)).Registration;
            },
            async refreshCt =>
            {
                target.Counted(
                    await target.Instance.RefreshCatalogueAsync(kind, held.EntityId, refreshCt)
                        .ConfigureAwait(false));
            });
    }
}

/// <summary>The add-all-missing job's id and the line it reports.</summary>
internal static class AddAllMissingJob
{
    public const string JobId = "add-all-missing";

    // Counts, never a list of scenes: the sentence must not grow with the entity.
    internal static string SummaryOf(AddAllMissingRun run)
    {
        if (run.NothingToRegister)
        {
            return "Nothing was added. No video has an ID from the metadata source Whisparr uses.";
        }

        return SummaryCounts.Outcome(
            "added",
            CountedNoun.Scene,
            run.Registered,
            run.Ending,
            (run.AlreadyHeld, "already in Whisparr"),
            (run.Excluded, "excluded in Whisparr"),
            (run.Refused, SummaryCounts.RefusedByWhisparr),
            (run.Unanswered, SummaryCounts.NotConfirmed));
    }
}
