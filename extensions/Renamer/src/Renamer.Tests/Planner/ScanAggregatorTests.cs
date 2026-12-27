using System.Text.Json;
using Renamer.Contracts;
using Renamer.Planner;
using static Renamer.Tests.TestSupport.VolumePaths;

namespace Renamer.Tests.Planner;

public sealed class ScanAggregatorTests
{
    private static string FolderOf(string path) => Path.GetDirectoryName(path)!.Replace('\\', '/');

    private static RenamerPlanItem Acting(int fileId, string oldPath, string newPath) =>
        new(fileId, oldPath, newPath, RenamerStatus.Rename, Path.GetFileName(newPath), FolderOf(newPath));

    private static RenamerPlanItem WithStatus(int fileId, RenamerStatus status)
    {
        string path = OnVol("C", $"{fileId}.mkv");
        return new(fileId, path, path, status, $"{fileId}.mkv", FolderOf(path), Reason: "seeded");
    }

    private static RenamerPlan Plan(RenamerFileKind kind, int entityId, params RenamerPlanItem[] items) =>
        new(entityId, kind, items);

    [Fact]
    public void ToSummary_StatusCountsSumToFileCount_AcrossEveryKindAndBucket()
    {
        var aggregator = new ScanAggregator();
        int fileId = 0;
        var statuses = Enum.GetValues<RenamerStatus>();

        foreach (var kind in new[] { RenamerFileKind.Video, RenamerFileKind.Image, RenamerFileKind.Audio })
        {
            foreach (var status in statuses)
            {
                fileId++;
                aggregator.Fold(Plan(kind, fileId, WithStatus(fileId, status)));
            }
        }

        var summary = aggregator.ToSummary("run", "user:1");

        Assert.Equal(3, summary.Kinds.Count);
        foreach (var kind in summary.Kinds)
        {
            Assert.All(kind.StatusCounts, c => Assert.Equal(1, c.Count));
            Assert.Equal(statuses, kind.StatusCounts.Select(c => c.Status));
        }

        Assert.Equal(statuses.Length * 3, aggregator.TotalFiles);
        Assert.Equal(ScanSummary.CurrentSchemaVersion, summary.SchemaVersion);
    }

    [Fact]
    public void ToSummary_KindWithNoEntities_IsAbsent_NotZeroFilled()
    {
        var aggregator = new ScanAggregator();
        aggregator.Fold(Plan(RenamerFileKind.Image, 1, WithStatus(1, RenamerStatus.NoOp)));

        var summary = aggregator.ToSummary("run", "user:1");

        Assert.Equal(RenamerFileKind.Image, Assert.Single(summary.Kinds).Kind);
        Assert.DoesNotContain(summary.Kinds, k => k.Kind == RenamerFileKind.Video);
    }

    [Fact]
    public void ToSummary_SerializedLength_DoesNotGrowWithEntitiesFolded()
    {
        // The aggregator's retained state is observed through the summary it materialises: entities
        // of the same shape serialize to the same structure whatever their number, differing only by
        // the digits of the counts.
        static string Summarize(int entities)
        {
            var aggregator = new ScanAggregator();
            for (int i = 1; i <= entities; i++)
            {
                aggregator.Fold(
                    Plan(RenamerFileKind.Video, i, Acting(i, OnVol("C", "a.mkv"), OnVol("D", "A.mkv"))));
            }

            return JsonSerializer.Serialize(
                aggregator.ToSummary("run", "user:1"), PreviewContracts.PreviewResponseJsonOptions);
        }

        string small = Summarize(10);
        string large = Summarize(10_000);

        Assert.True(large.Length - small.Length < 32,
            $"aggregate grew by {large.Length - small.Length} bytes over 3 orders of magnitude more entities");
    }
}
