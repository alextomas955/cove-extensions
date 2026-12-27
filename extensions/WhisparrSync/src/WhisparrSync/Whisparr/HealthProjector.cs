using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

internal static class HealthProjector
{
    // A row at the ok level is a check that passed, which the instance lists no problem for.
    // Null where the answer is not a list of rows at all.
    internal static IReadOnlyList<WhisparrHealthMessage>? Messages(string? body)
    {
        if (ArrayIn(body) is not { } rows)
        {
            return null;
        }

        var messages = new List<WhisparrHealthMessage>(rows.Count);
        foreach (var row in rows)
        {
            if (row is not JsonObject entry || Text(entry, "message") is not { Length: > 0 } message)
            {
                continue;
            }

            WhisparrHealthLevel? level = Text(entry, "type") switch
            {
                "notice" => WhisparrHealthLevel.Notice,
                "warning" => WhisparrHealthLevel.Warning,
                "error" => WhisparrHealthLevel.Error,
                _ => null,
            };

            if (level is { } read)
            {
                messages.Add(new WhisparrHealthMessage(
                    read, message, Text(entry, "wikiUrl") is { Length: > 0 } wiki ? wiki : null));
            }
        }

        return messages;
    }
}
