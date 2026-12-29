using Microsoft.AspNetCore.Http;
using WhisparrSync.Connection;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

internal sealed class SceneRegistrar(WhisparrTarget target)
{
    // A refusal counts as refused unless it says that the scene is there, so the user is not told a
    // catalogue is complete when it is not.
    internal static SceneRegistration Classify(WhisparrAnswer answer)
        => answer switch
        {
            { Taken: true } => SceneRegistration.Registered,
            AddedScene { AlreadyHeld: true } => SceneRegistration.AlreadyHeld,
            { Outcome: WhisparrOutcome.NoAnswer or WhisparrOutcome.TooLarge } => SceneRegistration.Unanswered,
            _ => SceneRegistration.Refused,
        };

    // Whisparr adds a scene released before the date that its studio or a performer in it is
    // monitored from unmonitored, whatever the add asks for. The entry in the answer says so, and
    // SceneWrites is for the caller that wants the scene monitored.
    //
    // Where its settings name no tag for such scenes, Whisparr instead turns the add down and puts
    // the scene on its exclusion list as it does. An add for a scene on that list takes it off, so
    // the same add sent again is accepted.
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

    // An add takes the scene off Whisparr's exclusion list, so a scene the user excluded is sent
    // none. An entry that a date gate made is not the user's choice, and does not leave the scene
    // out. A list that was not read cannot say the scene is not excluded.
    internal async Task<SyncRegistration> AddOwnedAsync(
        string foreignId, AddDefaults defaults, string? folder, CancellationToken ct)
    {
        var listed = await ReadExclusionBeforeActingAsync(foreignId, ct).ConfigureAwait(false);
        if (listed.Value is not { } exclusion)
        {
            return SyncRegistration.UnansweredBy(listed);
        }

        return exclusion.ByAPerson
            ? SyncRegistration.LeftOut
            : SyncRegistration.Offered(
                await AddAsync(foreignId, monitored: false, defaults, folder, ct).ConfigureAwait(false));
    }

    // An answer here does not end a row of unanswered requests: the add or the write after it takes
    // longer, so a Whisparr too busy for that can still answer this, and the run would never stop.
    // A list that Whisparr refused, or that cannot be read, counts as unanswered: no scene can be
    // decided without it, so each further one would fail the same way.
    internal async Task<WhisparrAnswer<SceneExclusionLookup>> ReadExclusionBeforeActingAsync(
        string foreignId, CancellationToken ct)
    {
        var listed = await target.Instance.FindSceneExclusionAsync(foreignId, ct).ConfigureAwait(false);
        if (listed.Value is null)
        {
            target.Unanswered.NotAnswered();
        }

        return listed;
    }
}
