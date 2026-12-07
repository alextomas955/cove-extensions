using System.Text.Json.Nodes;
using WhisparrSync.Import;

namespace WhisparrSync.Whisparr;

internal static class PayloadMember
{
    // A number renders as its invariant text, so an identifier carried as a JSON number or a JSON
    // string reaches the core in one form, and through the guard.
    internal static string? Identifier(JsonObject? owner, string member)
    {
        if (owner?[member] is not JsonValue value)
        {
            return null;
        }

        return RemoteIdGuard.Identifying(
            value.TryGetValue<string>(out var text) ? text : value.ToString());
    }

    // The instance-side row id of the entity a file was matched to. An absent member, one of
    // another type and a non-positive id all read as no match.
    internal static int? MatchedId(JsonObject row, string member)
        => row[member] is JsonObject matched
            && matched["id"] is JsonValue named
            && named.TryGetValue<int>(out var id)
            && id > 0
                ? id
                : null;
}
