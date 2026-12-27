using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Linking;

// How the files of a folder are handed over. A path of Windows does not come from the library on this
// disk, so it is given here.
public sealed class ImportBatchesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Whisparr on Windows refuses a file path spelled with forward slashes.
    [Fact]
    public async Task AFileInAWindowsFolderIsReadAndSentInThatSpelling()
    {
        var sent = new List<string>();
        await foreach (var part in ImportBatches.ComposedAsync(@"E:\media\videos", 7, ["a.mp4"], ReadAsync, Ct))
        {
            sent.AddRange(part.Entries.Select(entry => entry.Path));
        }

        Assert.Equal([@"E:\media\videos\a.mp4"], sent);
    }

    // Whisparr takes about a second to read a file. A part is sent while the rest is still to be read,
    // so a job that is stopped keeps what it sent.
    [Fact]
    public async Task ALargeFolderIsSentInPartsAsItIsRead()
    {
        var reads = 0;
        var readsAtEachPart = new List<int>();
        var files = Enumerable.Range(0, 250).Select(number => $"scene {number}.mp4");

        await foreach (var part in ImportBatches.ComposedAsync(
            "/one/videos", 7, files, (file, ct) =>
            {
                reads++;
                return ReadAsync(file, ct);
            }, Ct))
        {
            readsAtEachPart.Add(reads);
            Assert.Equal(readsAtEachPart.Count < 3 ? 100 : 50, part.Entries.Count);
        }

        Assert.Equal([100, 200, 250], readsAtEachPart);
    }

    private static Task<WhisparrAnswer<FileReading>> ReadAsync(string path, CancellationToken ct)
        => Task.FromResult(new WhisparrAnswer<FileReading>(WhisparrOutcome.Accepted, 200, new FileReading([], [])));
}
