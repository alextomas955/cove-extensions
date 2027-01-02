using Cove.Core.DTOs;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using ResearchAfterScan.Tests.TestSupport;

namespace ResearchAfterScan.Tests;

public sealed class ResearchAfterScanTests : IAsyncDisposable
{
    private const string ChildDidNotFinish =
        "Research stopped: a job it waited for did not finish. The next scan tries again.";

    private readonly CoveHost _cove = new();

    public ValueTask DisposeAsync() => _cove.DisposeAsync();

    [Fact]
    public async Task ARunTakesTheVideosWithAFileAndWithoutAMatch()
    {
        var plain = await _cove.AddVideoAsync();
        var failed = await _cove.AddResearchedVideoAsync(VideoMatchOutcomes.Failed);
        await _cove.AddResearchedVideoAsync(VideoMatchOutcomes.NoCandidates);
        await _cove.AddResearchedVideoAsync(VideoMatchOutcomes.BelowThreshold);
        await _cove.AddVideoAsync(video => video.Organized = true);
        await _cove.AddVideoAsync(video => video.ParentVideoId = plain);
        await _cove.AddVideoAsync(video => video.Files = []);
        await _cove.AddVideoAsync(video => video.RemoteIds =
            [new VideoRemoteId { Endpoint = "https://example.org/graphql", RemoteId = "1" }]);

        await _cove.ScanAsync();
        await _cove.RunEndAsync();

        Assert.Equal([[plain], [failed]], _cove.Research.Started.Select(research => research.VideoIds!));
    }

    [Fact]
    public async Task AVideoAddedDuringARunComesBeforeTheOlderOnesAndNoVideoIsTakenTwice()
    {
        var older = await _cove.AddVideosAsync(510);
        var added = 0;
        _cove.Research.Before = async (position, _) =>
        {
            if (position == 0 && added == 0)
            {
                added = await _cove.AddVideoAsync();
            }
        };
        // A failed video still qualifies. The first two keep the failures from stopping the run.
        _cove.Research.Outcome = position => position switch
        {
            0 => VideoMatchOutcomes.Applied,
            1 => VideoMatchOutcomes.BelowThreshold,
            _ => VideoMatchOutcomes.Failed,
        };

        await _cove.ScanAsync();
        var run = await _cove.RunEndAsync();

        older.Reverse();
        Assert.Equal(JobStatus.Completed, run.Status);
        Assert.Collection(
            _cove.Research.Started,
            first => Assert.Equal(older[..250], first.VideoIds!),
            second => Assert.Equal([added, .. older[250..499]], second.VideoIds!),
            third => Assert.Equal(older[499..], third.VideoIds!));
        Assert.Equal(
            "Researched 511 videos: 3 matched, 3 not matched, 505 failed. The next scan tries the failed ones again.",
            run.Summary);
    }

    [Fact]
    public async Task VideosThatFailedBeforeDoNotKeepANewVideoFromItsResearch()
    {
        List<int> failed = [];
        for (var i = 0; i < 30; i++)
        {
            failed.Add(await _cove.AddResearchedVideoAsync(VideoMatchOutcomes.Failed));
        }

        var added = await _cove.AddVideoAsync();
        _cove.Research.Outcome = _ => VideoMatchOutcomes.Failed;

        await _cove.ScanAsync();
        var run = await _cove.RunEndAsync();

        failed.Reverse();
        Assert.Equal(JobStatus.Failed, run.Status);
        Assert.Equal([[added], failed], _cove.Research.Started.Select(research => research.VideoIds!));
    }

    [Fact]
    public async Task ARunAsksOnceForAVideoWhoseResultCoveDidNotStore()
    {
        var failed = await _cove.AddResearchedVideoAsync(VideoMatchOutcomes.Failed);
        var plain = await _cove.AddVideoAsync();
        _cove.Research.Stores = false;

        await _cove.ScanAsync();
        await _cove.RunEndAsync();

        Assert.Equal([[plain], [failed]], _cove.Research.Started.Select(research => research.VideoIds!));
    }

    [Fact]
    public async Task ARunHashesOnlyTheVideosWithoutAHashAndFillsOnlyEmptyFields()
    {
        var hashed = await _cove.AddVideoAsync();
        var blank = await _cove.AddVideoAsync(
            video => video.Files.Single().Fingerprints = [new FileFingerprint { Type = "phash", Value = "" }]);
        var none = await _cove.AddVideoAsync(video => video.Files.Single().Fingerprints = []);

        await _cove.ScanAsync();
        await _cove.RunEndAsync();

        var hashing = Assert.Single(_cove.Generate.Started);
        Assert.Equal([none, blank], hashing.VideoIds!);
        Assert.Equal(
            new GenerateOptionsDto { VideoIds = hashing.VideoIds, Phashes = true, Thumbnails = false }, hashing);
        var research = Assert.Single(_cove.Research.Started);
        Assert.Equal([none, blank, hashed], research.VideoIds!);
        Assert.Empty(research.FieldStrategies!);
        Assert.Equal(["https://example.org/graphql"], research.Sources!);
        Assert.Equal(
            new IdentifyOptionsDto
            {
                VideoIds = research.VideoIds,
                FieldStrategies = research.FieldStrategies,
                Sources = research.Sources,
            },
            research);
    }

    [Fact]
    public async Task ARunHashesNothingWhenEveryVideoHasAHash()
    {
        await _cove.AddVideoAsync();

        await _cove.ScanAsync();
        await _cove.RunEndAsync();

        Assert.Single(_cove.Research.Started);
        Assert.Empty(_cove.Generate.Started);
    }

    [Fact]
    public async Task NoRunStartsWhenNoVideoQualifies()
    {
        await _cove.AddResearchedVideoAsync(VideoMatchOutcomes.Applied);

        await _cove.ScanAsync();

        Assert.Empty(_cove.Jobs.OfType(CoveHost.RunType));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task NoRunStartsWithoutAMetadataServer(string? address)
    {
        await _cove.AddVideoAsync();
        _cove.Configuration.Scraping.MetadataServers =
            address is null ? [] : [new MetadataServerInstance { Endpoint = address }];

        await _cove.ScanAsync();

        Assert.Empty(_cove.Jobs.OfType(CoveHost.RunType));
    }

    [Fact]
    public async Task ARunIsNotExclusiveAndReportsWhatItDoes()
    {
        await _cove.AddVideosAsync(3, video => video.Files.Single().Fingerprints = []);
        _cove.Generate.Before = _ => UntilReported("Making perceptual hashes");
        _cove.Research.Before = (position, _) => UntilReported($"Researched {position} of 3 videos");

        await _cove.ScanAsync();
        var run = await _cove.RunEndAsync();

        Assert.Equal(JobStatus.Completed, run.Status);
        Assert.Equal("[Research After Scan] Research unmatched videos", run.Description);
        Assert.False(_cove.Run.Exclusive);
        // The scan job still ran when the run asked for the hashes.
        Assert.True(_cove.Run.HasReported("Waiting for another job"));
    }

    [Fact]
    public async Task AScanThatEndsDuringARunStartsNoSecondRun()
    {
        await _cove.AddVideoAsync();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _cove.Research.Before = (_, _) => held.Task;
        await _cove.ScanAsync();

        await _cove.ScanAsync();
        Assert.Single(_cove.Jobs.OfType(CoveHost.RunType));

        held.SetResult();
        await _cove.RunEndAsync();
        await _cove.AddVideoAsync();
        await _cove.ScanAsync();
        Assert.Equal(2, _cove.Jobs.OfType(CoveHost.RunType).Count);
    }

    [Theory]
    [InlineData(Generate.JobType, false)]
    [InlineData(Research.JobType, false)]
    [InlineData(Generate.JobType, true)]
    [InlineData(Research.JobType, true)]
    public async Task AStoppedRunCancelsTheJobItWaitsFor(string waitsFor, bool shutdown)
    {
        await StartAndHoldAsync(waitsFor);

        if (shutdown)
        {
            await _cove.Extension.ShutdownAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            _cove.Jobs.Cancel(_cove.Run.Info.Id);
        }

        Assert.Equal(JobStatus.Cancelled, (await _cove.RunEndAsync()).Status);
        await CoveHost.WaitUntilAsync(
            () => _cove.Jobs.OfType(waitsFor).Single().Info.Status == JobStatus.Cancelled);
    }

    [Fact]
    public async Task ARunStopsWhenTheFirstVideosAllFailed()
    {
        await _cove.AddVideosAsync(40);
        _cove.Research.Outcome = _ => VideoMatchOutcomes.Failed;
        _cove.Research.Before = (position, ct) => position < 25 ? Task.CompletedTask : HoldAsync(ct);

        await _cove.ScanAsync();
        var run = await _cove.RunEndAsync();

        Assert.Equal(JobStatus.Failed, run.Status);
        Assert.Equal("Research stopped: the metadata servers did not answer. The next scan tries again.", run.Error);
        await CoveHost.WaitUntilAsync(
            () => _cove.Jobs.OfType(Research.JobType).Single().Info.Status == JobStatus.Cancelled);
    }

    [Theory]
    [InlineData(Generate.JobType)]
    [InlineData(Research.JobType)]
    public async Task ARunFailsWhenTheJobItWaitsForFails(string waitsFor)
    {
        await _cove.AddVideoAsync(video => video.Files.Single().Fingerprints = []);
        if (waitsFor == Generate.JobType)
        {
            _cove.Generate.Before = _ => throw new InvalidOperationException("the job broke");
        }
        else
        {
            _cove.Research.Before = (_, _) => throw new InvalidOperationException("the job broke");
        }

        await _cove.ScanAsync();
        var run = await _cove.RunEndAsync();

        Assert.Equal((JobStatus.Failed, ChildDidNotFinish), (run.Status, run.Error));
    }

    [Fact]
    public async Task ARunFailsWhenAPersonCancelsTheJobItWaitsFor()
    {
        await StartAndHoldAsync(Research.JobType);

        _cove.Jobs.Cancel(_cove.Jobs.OfType(Research.JobType).Single().Info.Id);
        var run = await _cove.RunEndAsync();

        Assert.Equal((JobStatus.Failed, ChildDidNotFinish), (run.Status, run.Error));
    }

    [Theory]
    [InlineData(1, 0, 0, "Researched 1 video: 1 matched, 0 not matched.")]
    [InlineData(2, 3, 0, "Researched 5 videos: 2 matched, 3 not matched.")]
    [InlineData(
        2, 1, 4, "Researched 7 videos: 2 matched, 1 not matched, 4 failed. The next scan tries the failed ones again.")]
    [InlineData(
        0, 0, 24, "Researched 24 videos: 0 matched, 0 not matched, 24 failed. The next scan tries the failed ones again.")]
    public async Task ARunEndsWithWhatItFound(int matched, int notMatched, int failed, string summary)
    {
        await _cove.AddVideosAsync(matched + notMatched + failed);
        string[] outcomes =
        [
            .. Enumerable.Repeat(VideoMatchOutcomes.Applied, matched),
            .. Enumerable.Repeat(VideoMatchOutcomes.BelowThreshold, notMatched),
            .. Enumerable.Repeat(VideoMatchOutcomes.Failed, failed),
        ];
        _cove.Research.Outcome = position => outcomes[position];

        await _cove.ScanAsync();

        Assert.Equal(summary, (await _cove.RunEndAsync()).Summary);
    }

    private static Task HoldAsync(CancellationToken ct) => Task.Delay(Timeout.InfiniteTimeSpan, ct);

    private Task UntilReported(string text) => CoveHost.WaitUntilAsync(() => _cove.Run.HasReported(text));

    private async Task StartAndHoldAsync(string waitsFor)
    {
        await _cove.AddVideoAsync(video => video.Files.Single().Fingerprints = []);
        if (waitsFor == Generate.JobType)
        {
            _cove.Generate.Before = HoldAsync;
        }
        else
        {
            _cove.Research.Before = (_, ct) => HoldAsync(ct);
        }

        await _cove.ScanAsync();
        await CoveHost.WaitUntilAsync(
            () => _cove.Jobs.OfType(waitsFor) is [{ Info.Status: JobStatus.Running }]);
    }
}
