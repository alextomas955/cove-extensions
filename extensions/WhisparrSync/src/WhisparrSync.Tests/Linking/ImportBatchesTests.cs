using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Linking;

// Which files of a folder are handed over. A path of Windows and a
// scene in another root folder do not come from the library on this disk, so they are given here.
public sealed class ImportBatchesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Whisparr links only inside one root folder. Between two it copies the file in full and says that
    // the import worked.
    [Theory]
    [InlineData("/one/videos", "/two/scenes/a", "/one|/two")]
    [InlineData("/library/inbox", "/library/rootA/Tushy", "/library|/library/rootA|/library/rootB")]
    [InlineData("/two/videos", "/one/scenes/a", "/one")]
    public async Task AFileInAnotherRootFolderThanItsSceneIsNeitherReadNorSent(
        string folder, string scene, string rootFolders)
    {
        var parts = await ComposedAsync(
            folder,
            new() { ["a.mp4"] = new RegisteredScene(7, scene) },
            rootFolders.Split('|'),
            _ => throw new InvalidOperationException("The file was read."));

        Assert.All(parts, part => Assert.Empty(part.Entries));
        Assert.Equal(1, parts.Sum(part => part.LeftUnderAnotherRoot));
    }

    // Whisparr on Windows refuses a file path spelled with forward slashes.
    [Fact]
    public async Task AFileInAWindowsFolderIsReadAndSentInThatSpelling()
    {
        var parts = await ComposedAsync(
            @"E:\media\videos",
            new() { ["a.mp4"] = new RegisteredScene(7, @"E:\media\scenes\a") },
            [@"E:\media"],
            Read);

        Assert.Equal(
            @"E:\media\videos\a.mp4", Assert.Single(Assert.Single(parts).Entries).Path);
    }

    // Whisparr takes about a second to read a file. A part is sent while the rest is still to be read,
    // so a job that is stopped keeps what it sent.
    [Fact]
    public async Task ALargeFolderIsSentInPartsAsItIsRead()
    {
        var reads = 0;
        var readsAtEachPart = new List<int>();
        var files = Enumerable.Range(0, 250).ToDictionary(
            number => $"scene {number}.mp4", number => new RegisteredScene(number + 1, "/one/scenes"));

        await foreach (var part in ImportBatches.ComposedAsync(
            "/one/videos", files, ["/one"], (file, _) =>
            {
                reads++;
                return Task.FromResult(Read(file));
            }, Ct))
        {
            readsAtEachPart.Add(reads);
            Assert.Equal(readsAtEachPart.Count < 3 ? 100 : 50, part.Entries.Count);
        }

        Assert.Equal([100, 200, 250], readsAtEachPart);
    }

    private static async Task<List<ImportBatch>> ComposedAsync(
        string folder,
        Dictionary<string, RegisteredScene> files,
        string[] rootFolders,
        Func<string, WhisparrAnswer<FileReading>> read)
    {
        var parts = new List<ImportBatch>();
        await foreach (var part in ImportBatches.ComposedAsync(
            folder, files, rootFolders, (file, _) => Task.FromResult(read(file)), Ct))
        {
            parts.Add(part);
        }

        return parts;
    }

    private static WhisparrAnswer<FileReading> Read(string path)
        => new(WhisparrOutcome.Accepted, 200, new FileReading([], []));
}
