using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

internal static class HealthProjector
{
    // Whisparr translates its sentences, so the message is known by the page it links.
    internal static bool SaysNoAutomaticSearch(WhisparrHealthMessage message)
        => message.WikiUrl?.Contains(
            "#no-indexers-available-with-automatic-search-enabled", StringComparison.Ordinal) is true;

    // A row at the ok level is a check that passed, so it is left out. Null where the answer is not
    // a list of rows.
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
