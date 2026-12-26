using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

internal enum SceneRegistration
{
    Registered,

    AlreadyHeld,

    // A scene the instance already held, moved to the folder the library run built for it. The
    // add-all-missing run never answers this.
    Moved,

    // On the instance's exclusion list, so it was sent no request that would take it off.
    Excluded,

    // The instance holds no row for it and the run was not to add one, so nothing was sent.
    NotHeld,

    // The instance holds no row for it, and the run could compose no add for it, so nothing was sent.
    NotAdded,

    Refused,

    // No readable answer says whether the instance took it. Also a scene that was sent no add, because
    // the read that says whether it is excluded had no readable answer.
    Unanswered,
}

// How the offers of one run ended. A value this does not name throws rather than counting as
// refused, so a new registration outcome cannot be dropped into another figure.
internal sealed class RegistrationTally
{
    internal int Registered { get; private set; }

    internal int AlreadyHeld { get; private set; }

    internal int Moved { get; private set; }

    internal int Excluded { get; private set; }

    internal int NotHeld { get; private set; }

    internal int NotAdded { get; private set; }

    internal int Refused { get; private set; }

    internal int Unanswered { get; private set; }

    internal void Record(SceneRegistration registration)
    {
        switch (registration)
        {
            case SceneRegistration.Registered:
                Registered++;
                break;
            case SceneRegistration.AlreadyHeld:
                AlreadyHeld++;
                break;
            case SceneRegistration.Moved:
                Moved++;
                break;
            case SceneRegistration.Excluded:
                Excluded++;
                break;
            case SceneRegistration.NotHeld:
                NotHeld++;
                break;
            case SceneRegistration.NotAdded:
                NotAdded++;
                break;
            case SceneRegistration.Refused:
                Refused++;
                break;
            case SceneRegistration.Unanswered:
                Unanswered++;
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(registration), registration, "This is not a registration outcome.");
        }
    }
}

internal enum AddAllMissingRunOutcome
{
    Completed,

    NothingToRegister,

    // Stopped part way. What was registered before the stop stays registered.
    Cancelled,
    // Whisparr stopped answering part way, so the scenes after it were not offered.
    StoppedAnswering,
}

// Counts only. A member listing the identifiers would grow with the entity.
internal sealed record AddAllMissingRun(
    AddAllMissingRunOutcome Outcome,
    int Registered,
    int AlreadyHeld,
    int Refused,
    int Excluded = 0,
    int Unanswered = 0)
{
    internal int Failed => Refused + Unanswered;

    internal bool EverySceneFailed
        => Outcome is AddAllMissingRunOutcome.Completed && Registered + AlreadyHeld + Excluded == 0;
}

// Offers one entity's scenes, one bounded request each. Each identifier is offered, counted and
// dropped, so nothing grows with the entity. Whether a scene is already held is the instance's own
// answer per row, never computed from a listing, so a second offer costs one request and changes
// nothing. The catalogue refresh follows the loop because a registration becomes visible only once
// one has run; it is issued even where every scene was held, and never on the cancelled path.
internal static class AddAllMissingPlanner
{
    // Transcribed from what the instance answers an add for a scene it already holds.
    internal const string AlreadyHeldErrorCode = "MovieExistsValidator";

    // The answering seam's own refusal is read before the status, because the bounded read states a
    // refusal on a success status and an empty body: an answer this product could not hold says
    // nothing about whether the scene was registered.
    //
    // The status separates an accepted registration from a refused one and nothing else: a scene
    // the instance already holds and a well-formed identifier no provider lists answer the same
    // status and content type. Only the error code tells them apart, so reading the status alone
    // would report a whole entity as already registered.
    //
    // Only that member is read. The rest of the refusal document carries a full stack trace and
    // reaches no count, no log line and no wire answer. A refusal nothing can be read out of is
    // counted as refused rather than held, so a reader is not told a catalogue is complete when it
    // is not.
    internal static SceneRegistration Classify(WhisparrResponse? answer)
    {
        if (answer is null || answer.Refusal is not MonitorRefusalKind.None)
        {
            return SceneRegistration.Unanswered;
        }

        if (WhisparrResponse.OutcomeOf(answer.StatusCode) == MonitorRefusalKind.None)
        {
            return SceneRegistration.Registered;
        }

        return NamesASceneAlreadyHeld(answer.Body) ? SceneRegistration.AlreadyHeld : SceneRegistration.Refused;
    }

    // A cancellation classifies the run as cancelled, never failed, and what was registered before
    // it stays registered. An empty identifier set answers its own outcome rather than a completed
    // run, because a run that did nothing still appears in the host's job list.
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
            return Ended(AddAllMissingRunOutcome.Cancelled);
        }
        catch (WhisparrStoppedAnsweringException)
        {
            return Ended(AddAllMissingRunOutcome.StoppedAnswering);
        }

        return Ended(offered == 0
            ? AddAllMissingRunOutcome.NothingToRegister
            : AddAllMissingRunOutcome.Completed);

        AddAllMissingRun Ended(AddAllMissingRunOutcome outcome)
            => new(
                outcome,
                tally.Registered,
                tally.AlreadyHeld,
                tally.Refused,
                tally.Excluded,
                tally.Unanswered);
    }

    private static bool NamesASceneAlreadyHeld(string? body)
        => WhisparrPayloadReader.ArrayIn(body) is { } refusals
            && refusals.OfType<JsonObject>().Any(
                refusal => refusal["errorCode"] is JsonValue code
                    && code.TryGetValue<string>(out var named)
                    && string.Equals(named, AlreadyHeldErrorCode, StringComparison.Ordinal));
}
