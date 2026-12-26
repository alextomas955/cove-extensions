using WhisparrSync.Adding;
using WhisparrSync.Jobs;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

// Counts only. A member listing the identifiers would grow with the entity.
internal sealed record AddAllMissingRun(
    RunEnding Ending,
    int Registered,
    int AlreadyHeld,
    int Refused,
    int Excluded = 0,
    int Unanswered = 0)
{
    internal int Failed => Refused + Unanswered;

    // The library holds no scene to offer.
    internal bool NothingToRegister => Ending is RunEnding.Reached && Offered == 0;

    internal bool EverySceneFailed
        => Ending is RunEnding.Reached && Offered > 0 && Failed == Offered;

    private int Offered => Registered + AlreadyHeld + Excluded + Failed;
}

// Offers one entity's scenes, one bounded request each. Each identifier is offered, counted and
// dropped, so nothing grows with the entity. Whether a scene is already held is the instance's own
// answer per row, never computed from a listing, so a second offer costs one request and changes
// nothing. The catalogue refresh follows the loop because a registration becomes visible only once
// one has run; it is issued even where every scene was held, and never on the cancelled path.
internal static class AddAllMissingPlanner
{
    // A cancellation classifies the run as cancelled, never failed, and what was registered before
    // it stays registered.
    internal static async Task<AddAllMissingRun> RunAsync(
        IAsyncEnumerable<string> identities,
        Func<string, CancellationToken, Task<SceneRegistration>> register,
        Func<CancellationToken, Task> refreshCatalogue,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(identities);
        ArgumentNullException.ThrowIfNull(register);
        ArgumentNullException.ThrowIfNull(refreshCatalogue);

        var tally = new RegistrationTally();
        var offered = 0;

        try
        {
            ct.ThrowIfCancellationRequested();
            await foreach (var identity in identities.WithCancellation(ct).ConfigureAwait(false))
            {
                ct.ThrowIfCancellationRequested();
                offered++;

                tally.Record(await register(identity, ct).ConfigureAwait(false));
            }

            if (offered > 0)
            {
                await refreshCatalogue(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Ended(RunEnding.Cancelled);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return Ended(RunEnding.StoppedAnswering);
        }

        return Ended(RunEnding.Reached);

        AddAllMissingRun Ended(RunEnding ending)
            => new(
                ending,
                tally.Registered,
                tally.AlreadyHeld,
                tally.Refused,
                tally.Excluded,
                tally.Unanswered);
    }
}
