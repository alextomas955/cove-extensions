using System.Globalization;
using Cove.Core.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Addressing;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Addressing;

// A bounded read whatever the root holds. A library reaches millions of files, so a read that
// materialised a root's files to pick one would answer correctly and be unusable.
public sealed class SampleFilePortTests : IAsyncLifetime
{
    private const string Root = "/library/vixen";

    private DbContext _db = null!;
    private SqliteConnection _connection = null!;
    private int _seeded;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
        => (_db, _connection) = await CoveContextFactory.CreateSqliteContextAsync();

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task ARootTheLibraryHoldsFilesUnderAnswersOneOfThemWithItsSize()
    {
        var seeded = await SeedFileAsync(Root + "/2026", 41);

        var sample = await PortOver().ReadSampleFileAsync(Root, TestCt);

        Assert.NotNull(sample);
        Assert.Equal(seeded, sample.Path);
        Assert.Equal(41, sample.Size);
    }

    [Fact]
    public async Task ARootTheLibraryHoldsNoFileUnderAnswersNothing()
    {
        await SeedFileAsync("/elsewhere/2026", 41);

        Assert.Null(await PortOver().ReadSampleFileAsync(Root, TestCt));
    }

    [Theory]
    [InlineData("/library/vixen")]
    [InlineData("\\library\\vixen")]
    [InlineData("/library/vixen/")]
    public async Task EitherSpellingOfTheRootAnswersTheSameFile(string spelling)
    {
        var seeded = await SeedFileAsync(Root + "/2026", 41);

        var sample = await PortOver().ReadSampleFileAsync(spelling, TestCt);

        Assert.NotNull(sample);
        Assert.Equal(seeded, sample.Path);
    }

    // The probes a run takes are repeatable only if the same root answers the same file.
    [Fact]
    public async Task ARootHoldingSeveralFilesAnswersTheSameOneEveryTime()
    {
        await SeedFileAsync(Root + "/2026", 41);
        await SeedFileAsync(Root + "/2025", 42);
        var port = PortOver();

        var first = await port.ReadSampleFileAsync(Root, TestCt);
        var second = await port.ReadSampleFileAsync(Root, TestCt);

        Assert.NotNull(first);
        Assert.Equal(first.Path, second?.Path);
    }

    // The first file was replaced or deleted since the last scan. Whisparr cannot have it at the size
    // the library holds, so asking about it would refuse a library path that is set up correctly.
    [Fact]
    public async Task AFileNoLongerOnDiskAtItsSizeIsPassedOverForOneThatIs()
    {
        await SeedFileAsync(Root + "/2025", 41);
        var onDisk = await SeedFileAsync(Root + "/2026", 42);

        var sample = await PortOver(sizeOnDisk: 42).ReadSampleFileAsync(Root, TestCt);

        Assert.Equal(onDisk, sample?.Path);
    }

    // The prefix carries the separator, so a sibling whose name begins with the root's own does not
    // answer for it.
    [Fact]
    public async Task ASiblingWhoseNameStartsWithTheRootsIsNotUnderIt()
    {
        await SeedFileAsync(Root + "22/2026", 41);

        Assert.Null(await PortOver().ReadSampleFileAsync(Root, TestCt));
    }

    [Fact]
    public async Task ABlankRootIsRefused()
        => await Assert.ThrowsAsync<ArgumentException>(
            () => PortOver().ReadSampleFileAsync("  ", TestCt));

    private SampleFilePort PortOver(long? sizeOnDisk = null) => new(_db, new PresentPaths(sizeOnDisk));

    private async Task<string> SeedFileAsync(string folderPath, long size)
    {
        var name = "scene " + (++_seeded).ToString(CultureInfo.InvariantCulture);
        var folder = new Folder { Path = folderPath };
        var video = new Video { Title = name };
        _db.AddRange(folder, video);
        await _db.SaveChangesAsync(TestCt);

        var file = new VideoFile
        {
            Basename = name + ".mp4",
            ParentFolderId = folder.Id,
            VideoId = video.Id,
            Size = size,
        };
        _db.Add(file);
        await _db.SaveChangesAsync(TestCt);
        return file.Path;
    }
}
