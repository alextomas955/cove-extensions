using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

/// <summary>Adds scenes to one Whisparr, and says what became of each add.</summary>
internal sealed class SceneRegistrar(FolderAddressTarget target, UnansweredRequests unanswered, ILogger log)
{
    // Transcribed from what the instance answers an add for a scene it already holds.
    internal const string AlreadyHeldErrorCode = "MovieExistsValidator";

    // A refusal the client stated is read before the status, because the bounded read states a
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

    /// <summary>What Whisparr answered an add, or null where no whole answer arrived.</summary>
    internal async Task<WhisparrResponse?> AddAsync(
        string foreignId, bool monitored, AddDefaults defaults, CancellationToken ct)
    {
        var answered = await Containment.AnswerOrNullAsync(
            () => AddPastDateGateAsync(foreignId, monitored, defaults, ct),
            Containment.Entities,
            target.Binding,
            log,
            ct).ConfigureAwait(false);
        if (answered is null)
        {
            unanswered.NotAnswered();
        }
        else
        {
            unanswered.Answered();
        }

        return answered;
    }

    // An add Whisparr accepts takes the scene off its exclusion list, so a scene a person excluded is
    // sent none. The entry a date gate made is no person's choice about the scene and does not leave
    // it out. A list that was not read cannot say the scene is not excluded.
    internal async Task<SyncRegistration> AddOwnedAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct)
    {
        var listed = await ReadExclusionBeforeActingAsync(foreignId, ct).ConfigureAwait(false);
        if (!listed.ReadCompleted)
        {
            return SyncRegistration.Offered(null);
        }

        return listed is { ExclusionId: not null, ByDateGate: false }
            ? SyncRegistration.LeftOut
            : SyncRegistration.Offered(
                await AddAsync(foreignId, monitored: false, defaults, ct).ConfigureAwait(false));
    }

    // An answer here does not end a row of unanswered requests: the add or the write after it takes
    // longer, so an instance too busy for that can still answer this and the run would never stop.
    internal async Task<SceneExclusionLookup> ReadExclusionBeforeActingAsync(
        string foreignId, CancellationToken ct)
    {
        var listed = await Containment.AnswerOrNullAsync(
            () => target.Filesystem.FindSceneExclusionAsync(foreignId, ct),
            "its exclusion list",
            target.Binding,
            log,
            ct).ConfigureAwait(false);
        if (listed is null)
        {
            unanswered.NotAnswered();
        }

        return listed ?? SceneExclusionLookup.DidNotComplete;
    }

    // Whisparr turns down an add for a scene released before the date its studio or performer is
    // monitored from, and puts the scene on its exclusion list as it does. It accepts an add for a
    // scene that is on the list and takes it off, so the same add sent again is the one that lands.
    private async Task<WhisparrResponse> AddPastDateGateAsync(
        string foreignId, bool monitored, AddDefaults defaults, CancellationToken ct)
    {
        var answered = await target.Filesystem.AddSceneAsync(foreignId, monitored, defaults, ct)
            .ConfigureAwait(false);
        if (answered.StatusCode != StatusCodes.Status409Conflict)
        {
            return answered;
        }

        var listed = await target.Filesystem.FindSceneExclusionAsync(foreignId, ct).ConfigureAwait(false);
        return listed.ByDateGate
            ? await target.Filesystem.AddSceneAsync(foreignId, monitored, defaults, ct).ConfigureAwait(false)
            : answered;
    }

    private static bool NamesASceneAlreadyHeld(string? body)
        => WhisparrPayloadReader.ArrayIn(body) is { } refusals
            && refusals.OfType<JsonObject>().Any(
                refusal => refusal["errorCode"] is JsonValue code
                    && code.TryGetValue<string>(out var named)
                    && string.Equals(named, AlreadyHeldErrorCode, StringComparison.Ordinal));
}
