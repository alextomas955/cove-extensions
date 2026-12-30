using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

namespace WhisparrSync.Tests.Refusals;

public sealed class SkippedReasonsTests
{
    // The reason that has a sentence of its own is named here only beside another one.
    [Theory]
    [InlineData("skipped", RefusalKind.NoRootFolderInThisLibraryPath, RefusalKind.NoRootFolderInThisLibraryPath)]
    [InlineData(
        "skipped (1 excluded, 1 with no root folder)",
        RefusalKind.NoRootFolderInThisLibraryPath,
        RefusalKind.SceneIsExcluded)]
    [InlineData(
        "skipped (more than one ThePornDB ID)",
        RefusalKind.SeveralIdentitiesInThisNamespace,
        RefusalKind.SeveralIdentitiesInThisNamespace)]
    [InlineData("skipped (movies)", RefusalKind.VideoIsMovie, RefusalKind.VideoIsMovie)]
    [InlineData("skipped (1 movie, 1 not in Whisparr)", RefusalKind.VideoIsMovie, RefusalKind.InstanceHoldsNoSuchEntity)]
    public void TheReasonsStandAfterTheWord(string expected, RefusalKind first, RefusalKind second)
    {
        var skipped = new SkippedReasons();
        skipped.Note(first);
        skipped.Note(second);

        Assert.Equal(expected, skipped.Words(MetadataSource.ThePornDb));
    }

    [Fact]
    public void EveryRefusalThatSkipsAnItemHasWords()
    {
        var skipped = new SkippedReasons();
        foreach (var refusal in Enum.GetValues<RefusalKind>())
        {
            if (RefusedUnit.OutcomeOf(refusal) is JobUnitOutcome.Skipped)
            {
                skipped.Note(refusal);
            }
        }

        Assert.StartsWith("skipped (1 ", skipped.Words(source: null), StringComparison.Ordinal);
    }
}
