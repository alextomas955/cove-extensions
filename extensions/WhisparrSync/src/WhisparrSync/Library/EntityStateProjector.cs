using System.Diagnostics;
using WhisparrSync.Contracts;

namespace WhisparrSync.Library;

// The one rule for the state a library card and the scene tab draw, so the browser restates none.
internal static class EntityStateProjector
{
    // Exclusion is decided first, so a scene that is both excluded and unheld reads as excluded.
    internal static WhisparrEntityState StateOf(bool excluded, MissingSceneState held)
        => excluded
            ? WhisparrEntityState.Excluded
            : held switch
            {
                MissingSceneState.NotAdded => WhisparrEntityState.NotAdded,
                MissingSceneState.Monitored => WhisparrEntityState.Monitored,
                MissingSceneState.Unmonitored => WhisparrEntityState.Unmonitored,
                MissingSceneState.StatusUnknown => WhisparrEntityState.StatusUnknown,
                _ => throw new UnreachableException(),
            };
}
