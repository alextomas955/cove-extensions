using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Adding;

// The classification travels with the answer rather than being derived here: it is read off the
// add's own refusal.
//
// InstanceId is read off the answer the offer already has, so reaching the entry afterwards costs
// no further request. Held is the row the lookup answered for a scene the instance already holds,
// and null where the add's refusal said so instead.
internal sealed record SyncRegistration(
    SceneRegistration Registration,
    WhisparrResponse? Answer,
    int? InstanceId,
    SceneOnInstance? Held = null)
{
    internal static SyncRegistration Offered(WhisparrResponse? answered)
        => new(
            SceneRegistrar.Classify(answered),
            answered,
            MonitoringProjector.EntityIdIn(answered?.Body));

    // On the instance's exclusion list, so no add was sent.
    internal static SyncRegistration LeftOut { get; } = new(SceneRegistration.Excluded, null, null);

    // No root folder reaches the scene's files, so no add was sent.
    internal static SyncRegistration NotAdded { get; } = new(SceneRegistration.NotAdded, null, null);

    // The instance said it holds the scene before any add was sent.
    internal static SyncRegistration HeldAs(SceneOnInstance row)
        => new(SceneRegistration.AlreadyHeld, null, row.InstanceId, row);
}
