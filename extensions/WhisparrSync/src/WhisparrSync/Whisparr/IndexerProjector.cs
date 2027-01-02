using System.Text.Json.Nodes;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary><c>Name</c> is empty where Whisparr gives none.</summary>
internal sealed record WhisparrIndexer(int Id, string Name, bool SearchesByItself, bool SearchesForAPerson);

internal static class IndexerProjector
{
    // A row also holds the address and the key of the indexer, so it is not kept. Null where one row
    // does not state its flag: Whisparr could then search an indexer that nothing here names.
    internal static IReadOnlyList<WhisparrIndexer>? ListIn(string body)
    {
        if (ArrayIn(body) is not { } rows)
        {
            return null;
        }

        var indexers = new List<WhisparrIndexer>(rows.Count);
        foreach (var row in rows)
        {
            if (row is not JsonObject indexer
                || PositiveId(indexer) is not { } id
                || Flag(indexer, "enableAutomaticSearch") is not { } searches)
            {
                return null;
            }

            indexers.Add(new WhisparrIndexer(id, Text(indexer, "name") ?? "", searches, Flag(indexer, "enableInteractiveSearch") is not false));
        }

        return indexers;
    }
}
