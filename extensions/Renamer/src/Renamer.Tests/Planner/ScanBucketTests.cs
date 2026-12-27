using Renamer.Planner;

namespace Renamer.Tests.Planner;

public sealed class ScanBucketTests
{
    // Every status but these three needs a look, a value this build does not know among them.
    [Fact]
    public void Of_PutsEveryStatusButTheThreeQuietOnesUnderAttention()
    {
        var quiet = new Dictionary<RenamerStatus, ScanBucketKind>
        {
            [RenamerStatus.Rename] = ScanBucketKind.WillChange,
            [RenamerStatus.Move] = ScanBucketKind.WillChange,
            [RenamerStatus.NoOp] = ScanBucketKind.NoChange,
        };

        Assert.All(
            Enum.GetValues<RenamerStatus>().Append((RenamerStatus)999),
            status => Assert.Equal(quiet.GetValueOrDefault(status, ScanBucketKind.Attention), ScanBucket.Of(status)));
    }
}
