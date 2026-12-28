using Renamer.Planner;
using static Renamer.Tests.TestSupport.VolumePaths;

namespace Renamer.Tests.Planner;

public sealed class BatchPreviewTests
{
    private static RenamerPlanItem Item(
        int fileId, string oldPath, string newPath, RenamerStatus status) =>
        new(fileId, oldPath, newPath, status, NewBasename: "x", TargetFolderPath: "x");

    [Fact]
    public void Empty_YieldsNoPairs_AndLightConfirm()
    {
        var summary = BatchPreview.Summarize([], new Dictionary<int, long>(), Budget, Mounts);

        Assert.Empty(summary.VolumePairs);
        Assert.Equal(ConfirmLevel.Light, summary.ConfirmLevel);
    }

    [Fact]
    public void NonActingItems_AreExcludedFromEveryAggregate()
    {
        var items = new[]
        {
            Item(1, OnVol("C", "a.mkv"), OnVol("C", "a.mkv"), RenamerStatus.NoOp),
            Item(2, OnVol("C", "b.mkv"), OnVol("D", "b.mkv"), RenamerStatus.SkipGated),
            Item(3, OnVol("C", "c.mkv"), OnVol("D", "c.mkv"), RenamerStatus.SkipCollision),
        };

        var summary = BatchPreview.Summarize(items, new Dictionary<int, long>(), Budget, Mounts);

        Assert.Empty(summary.VolumePairs);
        Assert.Equal(ConfirmLevel.Light, summary.ConfirmLevel);
    }

    [Fact]
    public void SameVolumeOnlyBatch_IsLight_WithNoCrossBytesOrPairs()
    {
        var items = new[]
        {
            Item(1, OnVol("C", "a.mkv"), OnVol("C", "an.mkv"), RenamerStatus.Rename),
            Item(2, OnVol("C", "b.mkv"), OnVol("C", "bn.mkv"), RenamerStatus.Rename),
            Item(3, OnVol("C", "c.mkv"), OnVol("C", "cn.mkv"), RenamerStatus.Move),
        };
        var sizes = new Dictionary<int, long> { [1] = 5L << 30, [2] = 5L << 30, [3] = 5L << 30 };

        var summary = BatchPreview.Summarize(items, sizes, Budget, Mounts);

        Assert.Empty(summary.VolumePairs);
        Assert.Equal(ConfirmLevel.Light, summary.ConfirmLevel);
    }

    [Fact]
    public void CrossVolumePairs_GroupByFromTo_WithCorrectCountAndSummedBytes()
    {
        var items = new[]
        {
            Item(1, OnVol("C", "a.mkv"), OnVol("D", "a.mkv"), RenamerStatus.Move),
            Item(2, OnVol("C", "b.mkv"), OnVol("D", "b.mkv"), RenamerStatus.Move),
            Item(3, OnVol("C", "c.mkv"), OnVol("E", "c.mkv"), RenamerStatus.Move),
        };
        var sizes = new Dictionary<int, long> { [1] = 1L << 30, [2] = 2L << 30, [3] = 4L << 30 };

        var summary = BatchPreview.Summarize(items, sizes, Budget, Mounts);

        var cToD = Assert.Single(summary.VolumePairs, p => p.From == RootOf("C") && p.To == RootOf("D"));
        Assert.Equal(2, cToD.Count);
        Assert.Equal(3L << 30, cToD.Bytes);

        var cToE = Assert.Single(summary.VolumePairs, p => p.From == RootOf("C") && p.To == RootOf("E"));
        Assert.Equal(1, cToE.Count);
        Assert.Equal(4L << 30, cToE.Bytes);
    }

    [Fact]
    public void MixedBatch_ExcludesSameVolumeFromThePairs()
    {
        var items = new[]
        {
            Item(1, OnVol("C", "stay.mkv"), OnVol("C", "stayn.mkv"), RenamerStatus.Rename),
            Item(2, OnVol("C", "go.mkv"), OnVol("D", "go.mkv"), RenamerStatus.Move),
        };
        var sizes = new Dictionary<int, long> { [1] = 9L << 30, [2] = 1L << 30 };

        var summary = BatchPreview.Summarize(items, sizes, Budget, Mounts);

        var pair = Assert.Single(summary.VolumePairs);
        Assert.Equal(1, pair.Count);
        Assert.Equal(1L << 30, pair.Bytes);
    }

    [Theory]
    [MemberData(nameof(CrossVolumeBatches))]
    public void CrossVolumeBatch_ConfirmLevel_RisesOnItemCount_Bytes_OrDestinationVolumeCount(
        int itemCount, long bytesPerItem, string[] destVolumes, ConfirmLevel expected)
    {
        var items = Enumerable.Range(1, itemCount)
            .Select(i =>
            {
                var dest = destVolumes[(i - 1) % destVolumes.Length];
                return Item(
                    i, OnVol("C", $"f{i}.mkv"), OnVol(dest, $"f{i}.mkv"), RenamerStatus.Move);
            })
            .ToArray();
        var sizes = items.ToDictionary(i => i.FileId, _ => bytesPerItem);

        var summary = BatchPreview.Summarize(items, sizes, Budget, Mounts);

        Assert.Equal(expected, summary.ConfirmLevel);
    }

    public static TheoryData<int, long, string[], ConfirmLevel> CrossVolumeBatches() => new()
    {
        { 2, 1L << 30, ["D"], ConfirmLevel.Standard },

        { 50, 1L, ["D"], ConfirmLevel.Heavy },

        { 1, 10L << 30, ["D"], ConfirmLevel.Heavy },

        { 2, 1L, ["D", "E"], ConfirmLevel.Heavy },
    };

    [Fact]
    public void CrossVolumeMove_IsFlagged_OneCharacterPastTheBudgetLessTheMintedSegment()
    {
        // The copy between volumes gets a name InFlightSuffixLength longer, and the planner limits only the final
        // path.
        int longestThatFits = Budget - PathOps.InFlightSuffixLength;

        var fits = Item(
            1, OnVol("C", "a.mkv"), OnVol("D", NameForPathLength(longestThatFits)),
            RenamerStatus.Move);
        var overflows = Item(
            2, OnVol("C", "b.mkv"), OnVol("D", NameForPathLength(longestThatFits + 1)),
            RenamerStatus.Move);

        // Checked first, because a wrong length would put both items on one side of the limit.
        Assert.Equal(longestThatFits, fits.NewFullPath.Length);
        Assert.Equal(longestThatFits + 1, overflows.NewFullPath.Length);

        Assert.False(BatchPreview.InFlightPathOverflows(fits, Budget, Mounts));
        Assert.True(BatchPreview.InFlightPathOverflows(overflows, Budget, Mounts));

        var summary = BatchPreview.Summarize([fits, overflows], new Dictionary<int, long>(), Budget, Mounts);

        Assert.Equal(1, summary.InFlightPathOverflowCount);
    }

    [Fact]
    public void SameVolumeMove_OfTheIdenticalOverBoundaryLength_IsNotFlagged()
    {
        // A move within one volume makes no temporary name.
        string overLength = NameForPathLength(Budget - PathOps.InFlightSuffixLength + 1);

        var sameVolume = Item(
            1, OnVol("C", "a.mkv"), OnVol("C", overLength), RenamerStatus.Rename);
        var crossVolume = Item(
            2, OnVol("C", "b.mkv"), OnVol("D", overLength), RenamerStatus.Move);

        Assert.Equal(crossVolume.NewFullPath.Length, sameVolume.NewFullPath.Length);

        Assert.False(BatchPreview.InFlightPathOverflows(sameVolume, Budget, Mounts));
        Assert.True(BatchPreview.InFlightPathOverflows(crossVolume, Budget, Mounts));

        var summary = BatchPreview.Summarize(
            [sameVolume, crossVolume], new Dictionary<int, long>(), Budget, Mounts);

        Assert.Equal(1, summary.InFlightPathOverflowCount);
    }

    [Fact]
    public void ANonActingItemPastTheBoundary_IsNotFlagged()
    {
        var skipped = Item(
            1,
            OnVol("C", "a.mkv"),
            OnVol("D", NameForPathLength(Budget - PathOps.InFlightSuffixLength + 1)),
            RenamerStatus.SkipCollision);

        Assert.False(BatchPreview.InFlightPathOverflows(skipped, Budget, Mounts));

        var summary = BatchPreview.Summarize([skipped], new Dictionary<int, long>(), Budget, Mounts);

        Assert.Equal(0, summary.InFlightPathOverflowCount);
    }
}
