using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

internal static class AfterRejectProjector
{
    /// <summary>
    /// The first three are Whisparr's answers about the scene, its download clients and its indexers, and null
    /// where it gave none. <paramref name="isPicked"/> is whether the user picked the release.
    /// </summary>
    internal static StuckAfterReject Of(
        string? entry, string? settings, IReadOnlyList<WhisparrIndexer>? indexers, bool isPicked)
    {
        if (ObjectIn(entry) is not { } row || NonBlankText(row, "title") is not { } title)
        {
            return StuckAfterReject.Unknown;
        }

        StuckNextSearch? search = (Flag(row, "monitored"), Flag(row, "isAvailable")) switch
        {
            (false, _) => StuckNextSearch.NotMonitored,
            (true, false) => StuckNextSearch.NotReleased,
            (true, true) => AfterAFailedDownload(settings, indexers, isPicked),
            _ => null,
        };
        return search is { } known ? new StuckAfterReject(known, title) : StuckAfterReject.Unknown;
    }

    // Whisparr treats a reject as a failed download.
    private static StuckNextSearch? AfterAFailedDownload(
        string? settings, IReadOnlyList<WhisparrIndexer>? indexers, bool isPicked)
    {
        if (ObjectIn(settings) is not { } all)
        {
            return null;
        }

        return (Flag(all, "autoRedownloadFailed"), Flag(all, "autoRedownloadFailedFromInteractiveSearch")) switch
        {
            (false, _) => StuckNextSearch.TurnedOff,
            (true, false) when isPicked => StuckNextSearch.Picked,
            (true, null) when isPicked => null,
            (true, _) when indexers is not null => indexers.Any(indexer => indexer.SearchesByItself)
                ? StuckNextSearch.Searches
                : StuckNextSearch.NoIndexer,
            _ => null,
        };
    }
}
