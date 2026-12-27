using Microsoft.AspNetCore.Http;
using WhisparrSync.Connection;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>Adds scenes to one Whisparr, and says what became of each add.</summary>
internal sealed class SceneRegistrar(WhisparrTarget target)
{
    // A refusal the instance gave is counted as refused unless it says that the scene is there, so a
    // reader is not told a catalogue is complete when it is not.
    internal static SceneRegistration Classify(WhisparrAnswer answer)
        => answer switch
        {
            { Taken: true } => SceneRegistration.Registered,
            AddedScene { AlreadyHeld: true } => SceneRegistration.AlreadyHeld,
            { Outcome: WhisparrOutcome.NoAnswer or WhisparrOutcome.TooLarge } => SceneRegistration.Unanswered,
            _ => SceneRegistration.Refused,
        };

    // Whisparr turns down an add for a scene released before the date its studio or performer is
    // monitored from, and puts the scene on its exclusion list as it does. It accepts an add for a
    // scene that is on the list and takes it off, so the same add sent again is the one that lands.
    //
    // Counted once, by its last answer, whatever number of requests it took.
    internal async Task<AddedScene> AddAsync(
        string foreignId, bool monitored, AddDefaults defaults, string? folder, CancellationToken ct)
    {
        var answered = await target.Instance.AddSceneAsync(foreignId, monitored, defaults, folder, ct)
            .ConfigureAwait(false);
        if (answered.StatusCode != StatusCodes.Status409Conflict)
        {
            return target.Counted(answered);
        }

        var listed = await target.Instance.FindSceneExclusionAsync(foreignId, ct).ConfigureAwait(false);
        return target.Counted(listed switch
        {
            { Value.ByDateGate: true } => await target.Instance
                .AddSceneAsync(foreignId, monitored, defaults, folder, ct).ConfigureAwait(false),
            { Outcome: WhisparrOutcome.NoAnswer }
                => new AddedScene(listed.Outcome, listed.StatusCode, Entry: null, AlreadyHeld: false),
            _ => answered,
        });
    }

    // An add Whisparr accepts takes the scene off its exclusion list, so a scene a person excluded is
    // sent none. The entry a date gate made is no person's choice about the scene and does not leave
    // it out. A list that was not read cannot say the scene is not excluded.
    internal async Task<SyncRegistration> AddOwnedAsync(
        string foreignId, AddDefaults defaults, string? folder, CancellationToken ct)
    {
        var listed = await ReadExclusionBeforeActingAsync(foreignId, ct).ConfigureAwait(false);
        if (listed.Value is not { } exclusion)
        {
            return SyncRegistration.Unanswered;
        }

        return exclusion.ByAPerson
            ? SyncRegistration.LeftOut
            : SyncRegistration.Offered(
                await AddAsync(foreignId, monitored: false, defaults, folder, ct).ConfigureAwait(false));
    }

    // An answer here does not end a row of unanswered requests: the add or the write after it takes
    // longer, so an instance too busy for that can still answer this and the run would never stop.
    internal async Task<WhisparrAnswer<SceneExclusionLookup>> ReadExclusionBeforeActingAsync(
        string foreignId, CancellationToken ct)
    {
        var listed = await target.Instance.FindSceneExclusionAsync(foreignId, ct).ConfigureAwait(false);
        if (listed.Outcome is WhisparrOutcome.NoAnswer)
        {
            target.Unanswered.NotAnswered();
        }

        return listed;
    }
}
