using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

/// <summary>What an instance holds for one card.</summary>
/// <remarks>
/// A null member is one the answering row carried no value for. <c>InstanceId</c> is the instance's
/// own id for the entry and <c>Path</c> is the folder it records the entry at. <c>Hidden</c> is
/// true for an entry the instance keeps off its own lists, which it does with a performer it only
/// knows from a scene's credits.
/// </remarks>
internal sealed record WhisparrHeldCard(bool? Monitored, bool? HasFile, int? InstanceId, string? Path, bool? Hidden)
{
    internal MissingSceneState State
        => Monitored switch
        {
            true => MissingSceneState.Monitored,
            false => MissingSceneState.Unmonitored,
            null => MissingSceneState.StatusUnknown,
        };
}
