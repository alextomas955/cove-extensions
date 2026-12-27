using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>One scene the instance holds an entry for, by its own id for it.</summary>
internal sealed record RegisteredScene(int EntityId)
{
    internal static RegisteredScene? In(string body)
        => ObjectIn(body) is { } scene && PositiveId(scene) is { } entityId
            ? new RegisteredScene(entityId)
            : null;
}

/// <summary>What came of adding one scene.</summary>
/// <remarks>
/// Entry is null where the instance did not take the add, or where its answer named no entry.
/// AlreadyHeld is a refusal that names a scene the instance holds, which its status alone does not
/// tell from an identifier no provider lists.
/// </remarks>
internal sealed record AddedScene(
    WhisparrOutcome Outcome, int? StatusCode, RegisteredScene? Entry, bool AlreadyHeld)
    : WhisparrAnswer(Outcome, StatusCode);
