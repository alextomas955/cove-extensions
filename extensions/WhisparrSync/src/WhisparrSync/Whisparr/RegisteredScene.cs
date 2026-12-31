using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>
/// <c>EntityId</c> is Whisparr's own id for the entry. <c>Monitored</c> is null where the answer did
/// not state it. <c>AwaitsRefresh</c> is true until Whisparr's own first refresh of the scene is over.
/// <c>Path</c> is the folder that Whisparr uses for it, and null where the answer did not state it.
/// </summary>
internal sealed record RegisteredScene(int EntityId, bool? Monitored, bool AwaitsRefresh, string? Path = null)
{
    internal static RegisteredScene? In(string body) => Of(ObjectIn(body));

    internal static RegisteredScene? InListOfOne(string body) => Of(ArrayIn(body) is [JsonObject scene] ? scene : null);

    // Whisparr takes the add options off a scene when the refresh and the scan after it are over.
    internal static bool AwaitsRefreshIn(JsonObject scene) => scene["addOptions"] is JsonObject;

    private static RegisteredScene? Of(JsonObject? scene)
        => scene is not null && PositiveId(scene) is { } entityId
            ? new RegisteredScene(entityId, Flag(scene, "monitored"), AwaitsRefreshIn(scene), Text(scene, "path"))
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
