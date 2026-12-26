using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

// The classification travels with the answer rather than being derived here: it is read off the
// add's own refusal.
//
// Entry is what the add or the move after it answered, so reaching the entry afterwards costs no
// further request. Held is the row the lookup answered for a scene the instance already holds, and
// null where the add's refusal said so instead.
internal sealed record SyncRegistration(
    SceneRegistration Registration, RegisteredScene? Entry = null, SceneOnInstance? Held = null)
{
    internal int? InstanceId => Entry?.EntityId ?? Held?.InstanceId;

    internal static SyncRegistration Offered(AddedScene added)
        => new(SceneRegistrar.Classify(added), added.Entry);

    // Nothing says whether the scene may be added, or whether the instance holds it, so no add was sent.
    internal static SyncRegistration Unanswered { get; } = new(SceneRegistration.Unanswered);

    // On the instance's exclusion list, so no add was sent.
    internal static SyncRegistration LeftOut { get; } = new(SceneRegistration.Excluded);

    // No root folder reaches the scene's files, so no add was sent.
    internal static SyncRegistration NotAdded { get; } = new(SceneRegistration.NotAdded);

    // The instance said it holds the scene before any add was sent.
    internal static SyncRegistration HeldAs(SceneOnInstance row)
        => new(SceneRegistration.AlreadyHeld, Held: row);
}
