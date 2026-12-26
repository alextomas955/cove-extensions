using WhisparrSync.Contracts;

namespace WhisparrSync.Monitoring;

// ListedScenesUnmarked is true where the whole back catalogue was asked for of an entity the
// instance already held. The instance applies the entity's flag only to scenes it adds from then
// on, so the scenes it already lists stay unmonitored until each is marked. An entity already
// monitored at that scope answers true as well: the run that marks its scenes may have stopped
// early, and asking again is how a person repeats it.
// AlreadyInThatState is true where the entity needed no change, so nothing was sent for it.
internal sealed record MonitorResolution(
    EntityMonitoringView View, bool ListedScenesUnmarked, bool AlreadyInThatState = false)
{
    public static implicit operator MonitorResolution(EntityMonitoringView view) => new(view, false);
}
