using WhisparrSync.LinkTree;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

// Entry is what the add or the move after it answered. Held is the row the lookup answered for a
// scene Whisparr already holds, and null where the add's refusal said so instead.
internal sealed record SyncRegistration(
    SceneRegistration Registration, RegisteredScene? Entry = null, SceneOnInstance? Held = null)
{
    internal int? InstanceId => Entry?.EntityId ?? Held?.InstanceId;

    // The folder of the scene, where Whisparr accepted an import of a file in it in this run. It imports the
    // file later, and that can fail.
    internal LinkedFolder? AttachedFrom { get; init; }

    internal bool FileAttached => AttachedFrom is not null;

    // Whether Whisparr records a file of the scene that is in its folder, so nothing was sent.
    internal bool FileRecorded { get; init; }

    // The answer that decided a scene that Whisparr refused or did not confirm. The log says why from it.
    internal WhisparrAnswer? Decided { get; init; }

    internal static SyncRegistration Offered(AddedScene added)
        => new(SceneRegistrar.Classify(added), added.Entry) { Decided = added };

    // Nothing says whether the scene may be added, or whether Whisparr holds it, so no add was
    // sent.
    internal static SyncRegistration UnansweredBy(WhisparrAnswer answer)
        => new(SceneRegistration.Unanswered) { Decided = answer };

    internal static SyncRegistration LeftOut { get; } = new(SceneRegistration.Excluded);

    // No root folder reaches the scene's files, so no add was sent.
    internal static SyncRegistration NotAdded { get; } = new(SceneRegistration.NotAdded);

    internal static SyncRegistration HeldAs(SceneOnInstance row)
        => new(SceneRegistration.AlreadyHeld, Held: row);
}
