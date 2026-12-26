using System.Text.Json.Nodes;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Which files of a folder are handed over, and how the parts of a run add up. A path of Windows and a
// scene in another root folder do not come from the library on this disk, so they are given here.
public sealed class ReflectOwnedPlannerTests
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

        Assert.All(parts, part => Assert.Null(part.Entries));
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
            @"E:\media\videos\a.mp4", Assert.Single(Assert.Single(parts).Entries!)!["path"]!.GetValue<string>());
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

        await foreach (var part in ReflectOwnedPlanner.ComposedFilesAsync(
            "/one/videos", files, ["/one"], (file, _) => Task.FromResult(Read(file, ++reads)), Ct))
        {
            readsAtEachPart.Add(reads);
            Assert.Equal(readsAtEachPart.Count < 3 ? 100 : 50, part.Entries!.Count);
        }

        Assert.Equal([100, 200, 250], readsAtEachPart);
    }

    // Read off what the reader is told, so a count that is left out of the total shows.
    [Fact]
    public void EveryCountOfAPartIsInTheTotalOfTheRun()
    {
        var part = new ReflectOwnedRun(
            ReflectOwnedRunOutcome.Completed,
            FoldersAttached: 1,
            FoldersRefused: 2,
            FoldersNotAddressed: 3,
            EntriesLeftUnderAnotherRoot: 4,
            FilesAttached: 5,
            ScenesWithoutAnEntry: 6,
            NamesNotComposedHere: 7,
            LinksRemoved: 8,
            LinksWaiting: 9,
            EntitiesGivenAFolder: 10,
            LinksMade: 11,
            LinksAlreadyThere: 12,
            LinksOnAnotherDevice: 13,
            LinksRefused: 14,
            FilesRefused: 15,
            FilesNotRead: 16,
            NoIdentifiedScene: true,
            PerformersListed: 17,
            PerformersNotAllListed: true);

        Assert.Equal(
            "20 folders created, 46 files linked, 10 imported by Whisparr, 4 folders refused, 30 not imported, "
                + "16 links removed, 18 waiting for a later job, 34 performers listed in Whisparr. "
                + "Some files were not linked. Their videos have no ID from the metadata source Whisparr uses. "
                + "Some files were not linked: Whisparr has their scene under a different root folder from the "
                + "files. Nothing was copied. "
                + "Some files were not linked: they are on a different drive from the studio's or performer's "
                + "folder. Nothing was copied. "
                + "Some files were not linked: Cove could not create a hard link to them. Give the account Cove "
                + "runs as write access to those files. "
                + "Some files were not imported: Whisparr gave no quality for them. "
                + "Some files were not linked. Whisparr does not have their scenes. "
                + "Cove could not list every performer in Whisparr. The next Link my files run tries again. "
                + "Some files in the folders Whisparr was given were not put there by Cove, so they were left alone.",
            ReflectOwnedJob.SummaryOf(ReflectOwnedJob.Untaken.Plus(part).Plus(part)));
    }

    [Fact]
    public void AStoppedPartStopsTheRunAndKeepsWhatWasLinked()
        => Assert.Equal(
            "4 imported by Whisparr, then cancelled.",
            ReflectOwnedJob.SummaryOf(
                new ReflectOwnedRun(ReflectOwnedRunOutcome.Completed, 1, 0, FilesAttached: 4)
                    .Plus(new ReflectOwnedRun(ReflectOwnedRunOutcome.Cancelled, 0, 0))));

    // Every scene in a library folder that Cove cannot write in meets the same refusal.
    [Fact]
    public void ALibraryFolderTwoPartsNameIsNamedOnce()
    {
        var part = ReflectOwnedJob.Untaken with
        {
            RootsWithNoTree = ["/data"],
            LibraryPathsWithNoRootFolder = ["/archive"],
        };

        var total = part.Plus(part).Plus(ReflectOwnedJob.Untaken with { RootsWithNoTree = ["/data2"] });

        Assert.Equal(["/data", "/data2"], total.RootsWithNoTree!.Order(StringComparer.Ordinal));
        Assert.Equal(["/archive"], total.LibraryPathsWithNoRootFolder!);
    }

    private static async Task<List<PlannedFiles>> ComposedAsync(
        string folder,
        Dictionary<string, RegisteredScene> files,
        string[] rootFolders,
        Func<string, WhisparrResponse?> read)
    {
        var parts = new List<PlannedFiles>();
        await foreach (var part in ReflectOwnedPlanner.ComposedFilesAsync(
            folder, files, rootFolders, (file, _) => Task.FromResult(read(file)), Ct))
        {
            parts.Add(part);
        }

        return parts;
    }

    private static WhisparrResponse? Read(string path) => Read(path, 1);

    private static WhisparrResponse? Read(string path, int row)
        => new(200, null, new JsonArray(new JsonObject
        {
            ["id"] = row,
            ["path"] = path,
            ["quality"] = new JsonObject { ["quality"] = new JsonObject { ["id"] = 7 } },
            ["languages"] = new JsonArray(new JsonObject { ["id"] = 1 }),
        }).ToJsonString());
}
