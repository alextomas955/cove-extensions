using WhisparrSync.Worker;

namespace WhisparrSync.Tests.Worker;

public sealed class WorkerScheduleTests
{
    [Theory]
    [InlineData("1", 1)]
    [InlineData("2", 2)]
    [InlineData("29", 29)]
    public void AVariableThatNamesAShorterPeriodShortensIt(string named, int expected)
        => Assert.Equal(expected, WorkerSchedule.WakeSecondsFrom(named));

    // Only downward, so nothing an operator sets can make the worker wake less often.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("30")]
    [InlineData("900")]
    [InlineData("twenty")]
    [InlineData("2.5")]
    [InlineData("0x2")]
    public void AnyOtherValueLeavesTheWorkerAtThirtySeconds(string? named)
        => Assert.Equal(30, WorkerSchedule.WakeSecondsFrom(named));
}
