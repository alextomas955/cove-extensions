using WhisparrSync.Import;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Import;

// Both directions this rule can be wrong in are asserted: stopping one record early skips an import
// for ever, and stopping one record late replays one. So is the tie, which the rule deliberately
// resolves towards replaying.
public sealed class WatermarkGuardTests
{
    private static readonly DateTimeOffset Noon = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheWalkStopsAtTheMark()
    {
        // Noon, Noon-1m, Noon-2m, Noon-3m; the mark sits on the third.
        var reading = Read(Descending(4), Noon.AddMinutes(-2));

        Assert.Equal(3, reading.Take);
        Assert.False(reading.Continue);
    }

    // The tie resolves towards reading a record twice rather than towards skipping one: a repeat is a
    // no-op under the resolved-path dedupe, and a skip is an import that never happens.
    [Fact]
    public void ARecordAtTheMarkIsTakenRatherThanSkipped()
    {
        var atOneInstant = new[] { Noon, Noon, Noon };

        Assert.Equal(3, Read(atOneInstant, Noon).Take);
    }

    [Fact]
    public void TwoRecordsSharingOneInstantAreBothTaken()
    {
        var reading = Read(
            [Noon, Noon, Noon.AddMinutes(-5)], Noon.AddMinutes(-1));

        Assert.Equal(2, reading.Take);
    }

    [Fact]
    public void APageTakenWholeContinues()
    {
        var reading = Read(Descending(3), Noon.AddMinutes(-30));

        Assert.Equal(3, reading.Take);
        Assert.True(reading.Continue);
    }

    [Fact]
    public void AnEmptyPageDoesNotContinue()
    {
        var reading = Read([], Noon.AddMinutes(-30), Noon);

        Assert.Equal(0, reading.Take);
        Assert.False(reading.Continue);
        Assert.Equal(Noon, reading.Newest);
    }

    [Fact]
    public void AnAscendingPageIsRefused()
    {
        var reading = Read(
            [Noon.AddMinutes(-5), Noon], Noon.AddMinutes(-30));

        Assert.True(reading.Refused);
        Assert.Equal(0, reading.Take);
        Assert.False(reading.Continue);
    }

    // Records arriving at the head of an offset-paged history push the window back, so the next
    // page begins inside the one already read. By the instants alone that is the shape of a route
    // not paging at all; the shared ids tell the two apart and say where the walk has not read yet.
    [Fact]
    public void APageTheRouteShiftedIsReadOnFromTheFirstUnseenRecord()
    {
        var reading = Read(
            [Noon.AddMinutes(-1), Noon.AddMinutes(-2), Noon.AddMinutes(-3), Noon.AddMinutes(-4)],
            Noon.AddMinutes(-30),
            Noon,
            previous: Page([Noon, Noon, Noon.AddMinutes(-1), Noon.AddMinutes(-2)], 31),
            firstId: 29);

        Assert.False(reading.Refused);
        Assert.Equal(2, reading.Skip);
        Assert.Equal(2, reading.Take);
        Assert.True(reading.Continue);
    }

    // The control for the shift above: a rule that let every page through the across-page order
    // check would walk a route answering out of order.
    [Fact]
    public void APageOfUnseenRecordsThatDoesNotFollowTheOneBeforeItIsRefused()
    {
        var reading = Read(
            Descending(3),
            Noon.AddMinutes(-30),
            Noon,
            previous: Page([Noon.AddMinutes(-5), Noon.AddMinutes(-10)], 30));

        Assert.True(reading.Refused);
        Assert.Equal(0, reading.Take);
    }

    // The control for the refusal above: without it that assertion would equally pass against a rule
    // that refused every page carrying a predecessor.
    [Fact]
    public void APageContinuingFromTheOneBeforeItIsAccepted()
    {
        var reading = Read(
            [Noon.AddMinutes(-10), Noon.AddMinutes(-11)],
            Noon.AddMinutes(-30),
            Noon,
            previous: Page([Noon.AddMinutes(-10)], 30));

        Assert.False(reading.Refused);
        Assert.Equal(2, reading.Take);
    }

    // The shape a route ignoring its page parameter produces. Its instants descend within the page and
    // from the previous one, so the ids are the whole of what refuses it.
    [Fact]
    public void APageCarryingEveryRecordOfTheOneBeforeItIsRefused()
    {
        var reading = Read(
            [Noon, Noon, Noon],
            Noon.AddMinutes(-30),
            Noon,
            previous: Page([Noon, Noon, Noon], 31),
            firstId: 31);

        Assert.True(reading.Refused);
        Assert.Equal(0, reading.Take);
        Assert.False(reading.Continue);
    }

    // The control for the refusal above, and the shape a bulk import of more than one page of records
    // at one instant produces: by the instants alone the two are the same page, and refusing this one
    // is how the run past it is never reached.
    [Fact]
    public void APageOfUnseenRecordsRepeatingThePreviousRangeIsWalked()
    {
        var reading = Read(
            [Noon, Noon, Noon],
            Noon.AddMinutes(-30),
            Noon,
            previous: Page([Noon, Noon, Noon], 31));

        Assert.False(reading.Refused);
        Assert.Equal(0, reading.Skip);
        Assert.Equal(3, reading.Take);
        Assert.True(reading.Continue);
    }

    [Fact]
    public void TheNewestInstantIsCarriedRatherThanRecomputed()
    {
        var reading = Read(
            [Noon.AddMinutes(-10)], Noon.AddMinutes(-30), Noon, previous: Page([Noon.AddMinutes(-5)], 30));

        Assert.Equal(Noon, reading.Newest);
    }

    private static WatermarkReading Read(
        IReadOnlyList<DateTimeOffset> instants,
        DateTimeOffset mark,
        DateTimeOffset? newest = null,
        IReadOnlyList<HistoryRecord>? previous = null,
        long firstId = 28)
        => WatermarkGuard.Read(Page(instants, firstId), mark, newest, previous);

    // The ids of a history fall by one from each record to the next older one.
    private static HistoryRecord[] Page(IReadOnlyList<DateTimeOffset> instants, long firstId)
        => [.. instants.Select((at, index) => new HistoryRecord(at, firstId - index, null))];

    private static DateTimeOffset[] Descending(int count)
        => [.. Enumerable.Range(0, count).Select(index => Noon.AddMinutes(-index))];
}
