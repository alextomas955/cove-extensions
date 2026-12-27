using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary><c>EntityId</c> is Whisparr's own id for the entry.</summary>
internal sealed record RegisteredScene(int EntityId)
{
    internal static RegisteredScene? In(string body)
        => ObjectIn(body) is { } scene && PositiveId(scene) is { } entityId
            ? new RegisteredScene(entityId)
            : null;
}

/// <summary>
/// <c>Entry</c> is null where Whisparr did not take the add, or named no entry in its answer.
/// <c>AlreadyHeld</c> is a refusal that names a scene Whisparr holds. The status alone does not
/// tell that from an identifier no provider lists.
/// </summary>
internal sealed record AddedScene(
    WhisparrOutcome Outcome, int? StatusCode, RegisteredScene? Entry, bool AlreadyHeld)
    : WhisparrAnswer(Outcome, StatusCode);
