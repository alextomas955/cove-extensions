using System.Text.Json.Nodes;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

public sealed class ReflectOwnedPlannerTests
{
    // The linking import mode copies the whole file whenever the file and the entry it is written to
    // are not on one filesystem, and reports it as a successful import.
    [Fact]
    public async Task AFileUnderADifferentRootFromItsEntryIsLeftRatherThanCopied()
    {
        var planned = await Composed(
            "/one/videos",
            new Dictionary<string, RegisteredScene>(StringComparer.Ordinal)
            {
                ["a.mp4"] = new RegisteredScene(7, "/two/scenes/a"),
            },
            ["/one", "/two"],
            (_, _) => throw new InvalidOperationException("A file it does not send is never read."),
            TestContext.Current.CancellationToken);

        Assert.Null(planned.Entries);
        Assert.Equal(1, planned.LeftUnderAnotherRoot);
    }

    // The roots nest, so the most specific one has to answer for each path. Taking the first
    // declared root would answer the parent for both and see one root where there are two.
    [Fact]
    public async Task UnderNestedRootsTheMostSpecificRootDecidesWhereAFileSits()
    {
        var planned = await Composed(
            "/library/inbox",
            new Dictionary<string, RegisteredScene>(StringComparer.Ordinal)
            {
                ["a.mp4"] = new RegisteredScene(2, "/library/rootA/Tushy"),
            },
            ["/library", "/library/rootA", "/library/rootB"],
            (_, _) => throw new InvalidOperationException("A file it does not send is never read."),
            TestContext.Current.CancellationToken);

        Assert.Null(planned.Entries);
        Assert.Equal(1, planned.LeftUnderAnotherRoot);
    }

    [Fact]
    public async Task AFileInNoRootFolderIsLeftWhereItsEntryIsInOne()
    {
        var planned = await Composed(
            "/two/videos",
            new Dictionary<string, RegisteredScene>(StringComparer.Ordinal)
            {
                ["a.mp4"] = new RegisteredScene(7, "/one/scenes/a"),
            },
            ["/one"],
            (_, _) => throw new InvalidOperationException("A file it does not send is never read."),
            TestContext.Current.CancellationToken);

        Assert.Null(planned.Entries);
        Assert.Equal(1, planned.LeftUnderAnotherRoot);
    }

    // Under one root the link is a link, so the file is composed and sent.
    [Fact]
    public async Task AFileUnderTheSameRootAsItsEntryIsSent()
    {
        var planned = await Composed(
            "/one/videos",
            new Dictionary<string, RegisteredScene>(StringComparer.Ordinal)
            {
                ["a.mp4"] = new RegisteredScene(7, "/one/scenes/a"),
            },
            ["/one", "/two"],
            (file, _) => Task.FromResult<WhisparrResponse?>(
                new WhisparrResponse(200, null, Read(file, 7))),
            TestContext.Current.CancellationToken);

        var entry = Assert.IsType<JsonObject>(Assert.Single(planned.Entries!));
        Assert.Equal(7, entry["movieId"]!.GetValue<int>());
        Assert.Equal("/one/videos/a.mp4", entry["path"]!.GetValue<string>());
        Assert.Equal(0, planned.LeftUnderAnotherRoot);
    }

    // Whisparr on Windows refuses a file path spelled with forward slashes.
    [Fact]
    public async Task AFileInAWindowsFolderIsSentInThatSpelling()
    {
        var asked = new List<string>();

        await Composed(
            "E:\\media\\videos",
            new Dictionary<string, RegisteredScene>(StringComparer.Ordinal)
            {
                ["a.mp4"] = new RegisteredScene(7, "E:\\media\\scenes\\a"),
            },
            ["E:\\media"],
            (file, _) =>
            {
                asked.Add(file);
                return Task.FromResult<WhisparrResponse?>(null);
            },
            TestContext.Current.CancellationToken);

        Assert.Equal(["E:\\media\\videos\\a.mp4"], asked);
    }

    // A file the instance read no quality for comes back carrying the unknown quality it was asked
    // with. Sending that back would store a file the instance then treats as below every profile and
    // replaces, so the file is left rather than sent.
    [Fact]
    public async Task AFileTheInstanceReadNoQualityForIsLeftRatherThanSentUnknown()
    {
        var planned = await Composed(
            "/one/videos",
            new Dictionary<string, RegisteredScene>(StringComparer.Ordinal)
            {
                ["a.mp4"] = new RegisteredScene(7, "/one/scenes/a"),
            },
            ["/one"],
            (file, _) => Task.FromResult<WhisparrResponse?>(
                new WhisparrResponse(200, null, Read(file, 0))),
            TestContext.Current.CancellationToken);

        Assert.Null(planned.Entries);
        Assert.Equal(0, planned.LeftUnderAnotherRoot);
        Assert.Equal(1, planned.NotRead);
    }

    // A folder of a few thousand files reads for about a second a file. Held back until the last one
    // was read it would show nothing for half an hour and lose all of it on a stop, so each batch is
    // handed over while the rest of the folder is still being read.
    [Fact]
    public async Task ALargeFolderHandsOverItsFirstBatchBeforeReadingTheRest()
    {
        const int held = 250;
        var identified = new Dictionary<string, RegisteredScene>(StringComparer.Ordinal);
        for (var index = 0; index < held; index++)
        {
            identified[$"scene {index}.mp4"] = new RegisteredScene(index + 1, "/one/scenes");
        }

        var reads = 0;
        var readsWhenFirstArrived = -1;
        var sizes = new List<int>();

        await foreach (var batch in ReflectOwnedPlanner.ComposedFilesAsync(
            "/one/videos",
            identified,
            ["/one"],
            (file, _) =>
            {
                reads++;
                return Task.FromResult<WhisparrResponse?>(
                    new WhisparrResponse(200, null, Read(file, 7)));
            },
            TestContext.Current.CancellationToken))
        {
            if (readsWhenFirstArrived < 0)
            {
                readsWhenFirstArrived = reads;
            }

            sizes.Add(batch.Entries?.Count ?? 0);
        }

        Assert.Equal(ReflectOwnedPlanner.FilesAttachedAtOnce, readsWhenFirstArrived);
        Assert.Equal(held, sizes.Sum());
        Assert.All(sizes, size => Assert.True(size <= ReflectOwnedPlanner.FilesAttachedAtOnce));
        Assert.Equal(3, sizes.Count);
    }

    // The composer hands over a batch at a time. These cases are about what it composes rather
    // than about how it is delivered, so the batches are folded back into one result here.
    private static async Task<PlannedFiles> Composed(
        string instanceFolder,
        IReadOnlyDictionary<string, RegisteredScene> identified,
        IReadOnlyList<string> instanceRoots,
        Func<string, CancellationToken, Task<WhisparrResponse?>> readFile,
        CancellationToken ct)
    {
        var entries = new JsonArray();
        var left = 0;
        var notRead = 0;
        await foreach (var batch in ReflectOwnedPlanner
            .ComposedFilesAsync(
                instanceFolder, identified, instanceRoots, readFile, ct)
            .ConfigureAwait(false))
        {
            left += batch.LeftUnderAnotherRoot;
            notRead += batch.NotRead;
            foreach (var entry in batch.Entries ?? [])
            {
                entries.Add(entry!.DeepClone());
            }
        }

        return new PlannedFiles(entries.Count == 0 ? null : entries, left, notRead);
    }

    // The instance answers a reading with the row it was asked about, carrying the quality it read
    // from the file. Zero is what it answers where it read none.
    private static string Read(string path, int qualityId)
        => new JsonArray(new JsonObject
        {
            ["path"] = path,
            ["quality"] = new JsonObject { ["quality"] = new JsonObject { ["id"] = qualityId } },
            ["languages"] = new JsonArray(new JsonObject { ["id"] = qualityId == 0 ? 0 : 1 }),
        }).ToJsonString();

    // The walk carries one total over a library of folders, so every figure a part reports has to
    // survive the fold. A member added and left out of Plus reads as a run that did nothing.
    [Fact]
    public void EveryFigureAPartCarriesSurvivesTheFold()
    {
        var first = new ReflectOwnedRun(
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
            FilesNotRead: 16);

        var total = first.Plus(first);

        Assert.Equal(
            [2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30, 32],
            new[]
            {
                total.FoldersAttached,
                total.FoldersRefused,
                total.FoldersNotAddressed,
                total.EntriesLeftUnderAnotherRoot,
                total.FilesAttached,
                total.ScenesWithoutAnEntry,
                total.NamesNotComposedHere,
                total.LinksRemoved,
                total.LinksWaiting,
                total.EntitiesGivenAFolder,
                total.LinksMade,
                total.LinksAlreadyThere,
                total.LinksOnAnotherDevice,
                total.LinksRefused,
                total.FilesRefused,
                total.FilesNotRead,
            });
        Assert.True(first.Plus(first with { NoIdentifiedScene = true }).NoIdentifiedScene);
    }

    // What was registered before the stop stays registered, so the total says so and reads as
    // stopped rather than as a run that found nothing.
    [Fact]
    public void APartThatWasStoppedStopsTheWholeTotal()
    {
        var walked = new ReflectOwnedRun(ReflectOwnedRunOutcome.Completed, 1, 0, FilesAttached: 4);
        var stopped = new ReflectOwnedRun(ReflectOwnedRunOutcome.Cancelled, 0, 0);

        var total = walked.Plus(stopped);

        Assert.Equal(ReflectOwnedRunOutcome.Cancelled, total.Outcome);
        Assert.Equal(4, total.FilesAttached);
    }

    // A root nothing can be written under refuses every entity beneath it, and a library holds as
    // many entities as it holds scenes.
    [Fact]
    public void TwoEntitiesUnderOneRootThatCouldNotBeBuiltUnderNameItOnce()
    {
        var refused = new ReflectOwnedRun(
            ReflectOwnedRunOutcome.Completed,
            0,
            0,
            RootsWithNoTree: ["/data"],
            LibraryPathsWithNoRootFolder: ["/archive"]);

        var total = refused.Plus(refused).Plus(
            new ReflectOwnedRun(
                ReflectOwnedRunOutcome.Completed, 0, 0, RootsWithNoTree: ["/data2"]));

        Assert.Equal(["/data", "/data2"], total.RootsWithNoTree!.Order(StringComparer.Ordinal));
        Assert.Equal(["/archive"], total.LibraryPathsWithNoRootFolder!);
    }
}
