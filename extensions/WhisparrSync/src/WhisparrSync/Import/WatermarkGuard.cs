using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

// Refused means the page could not be placed against the history already read. Skip counts leading
// records the previous page already carried, and Take counts from there. Continue means an older
// page may hold more.
internal sealed record WatermarkReading(
    bool Refused, int Skip, int Take, bool Continue, DateTimeOffset? Newest);

// How far into a page a backstop walk reads, and what the stored mark becomes. A record whose
// instant equals the mark is taken again, because two can share one instant.
//
// A page is placed against the one before it by the ids they share. New records at the head push
// the pages back, so a page can open on the records the previous one ended with, and is read on
// from the first new one. A page that repeats the whole previous one is refused.
internal static class WatermarkGuard
{
    // A page that shares no record with the previous one and starts newer than its oldest instant
    // is refused, because the pages then do not descend through the history.
    internal static WatermarkReading Read(
        IReadOnlyList<HistoryRecord> page,
        DateTimeOffset mark,
        DateTimeOffset? newest,
        IReadOnlyList<HistoryRecord>? previous)
    {
        var skip = previous is null ? 0 : SharedWith(previous, page);
        var follows = previous is null
            || (skip == 0 ? Descends(previous[^1], page) : skip < previous.Count);
        if (!follows || !page.Zip(page.Skip(1)).All(pair => pair.Second.At <= pair.First.At))
        {
            return new WatermarkReading(true, 0, 0, false, newest);
        }

        var take = page.Skip(skip).TakeWhile(record => record.At >= mark).Count();
        return new WatermarkReading(
            false,
            skip,
            take,
            skip + take == page.Count && take > 0,
            newest ?? (page.Count > 0 ? page[0].At : null));
    }

    // How many records the page opens with that the previous page ended with. The longest overlap
    // wins.
    private static int SharedWith(IReadOnlyList<HistoryRecord> previous, IReadOnlyList<HistoryRecord> page)
    {
        for (var length = Math.Min(previous.Count, page.Count); length > 0; length--)
        {
            if (previous.Skip(previous.Count - length).Select(record => record.Id)
                .SequenceEqual(page.Take(length).Select(record => record.Id)))
            {
                return length;
            }
        }

        return 0;
    }

    private static bool Descends(HistoryRecord from, IReadOnlyList<HistoryRecord> page)
        => page.Count == 0 || page[0].At <= from.At;
}
