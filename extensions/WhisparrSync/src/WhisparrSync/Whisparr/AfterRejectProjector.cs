using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

internal static class AfterRejectProjector
{
    /// <summary>
    /// The first two are Whisparr's answers about the scene and about its download clients, and null where it
    /// gave none. <paramref name="isPicked"/> is whether the user picked the release.
    /// </summary>
    internal static StuckAfterReject Of(string? entry, string? settings, bool isPicked)
    {
        if (ObjectIn(entry) is not { } row || NonBlankText(row, "title") is not { } title)
        {
            return StuckAfterReject.Unknown;
        }

        StuckNextSearch? search = (Flag(row, "monitored"), Flag(row, "isAvailable")) switch
        {
            (false, _) => StuckNextSearch.NotMonitored,
            (true, false) => StuckNextSearch.NotReleased,
            (true, true) => SearchesAgain(settings, isPicked) switch
            {
                true => StuckNextSearch.Searches,
                false => StuckNextSearch.TurnedOff,
                null => null,
            },
            _ => null,
        };
        return search is { } known ? new StuckAfterReject(known, title) : StuckAfterReject.Unknown;
    }

    // Whisparr treats a reject as a failed download.
    private static bool? SearchesAgain(string? settings, bool isPicked)
    {
        if (ObjectIn(settings) is not { } all)
        {
            return null;
        }

        var searches = Flag(all, "autoRedownloadFailed");
        return searches is true && isPicked ? Flag(all, "autoRedownloadFailedFromInteractiveSearch") : searches;
    }
}
