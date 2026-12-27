using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

// Where a walk stops on one page, and where the mark moves to. Refused means the page could not be
// placed against the history already read, so the walk imports nothing from it. Skip counts
// leading records the previous page already carried, and Take counts from there. Continue means
// the page held nothing past what was skipped and taken, so an older page may hold more.
internal sealed record WatermarkReading(
    bool Refused, int Skip, int Take, bool Continue, DateTimeOffset? Newest);

// The stop rule a backstop walk runs on: how far into a page it reads, and what the stored mark
// becomes. A record whose instant equals the mark is taken again, so two sharing one instant may be
// read twice; the dedupe downstream is by resolved path.
//
// A page is placed against the one before it by the ids they share. One repeating the whole
// previous page is refused. One opening on the records the previous page ended with is a window the
// route shifted under the walk, records arriving at the head of an offset-paged history pushing it
// back, and is read on from the first record not yet seen.
internal static class WatermarkGuard
{
    // A page that shares no record with the previous one and starts newer than its oldest instant is
    // refused, because the pages are then not descending through the history.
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
    // wins, so a page the route shifted is read on from the first record the walk has not seen.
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
