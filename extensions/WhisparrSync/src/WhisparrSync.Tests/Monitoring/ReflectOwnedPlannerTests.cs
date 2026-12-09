using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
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
    }

    private const string MediaManagementFixture = "whisparr-v5-5.0.0.320-media-management.json";

    private const string NamingFixture = "whisparr-v5-5.0.0.320-naming.json";

    // The members the instance states its scene renaming under, transcribed from a running instance
    // rather than read off the reader under test, which would agree with the reader whatever it
    // named.
    private static readonly string[] RenameMembers = ["renameMovies", "renameScenes"];

    // The instance's own naming body with every renaming member set as asked, so a case states the
    // one fact it is about and carries the rest of the resource as the build sent it.
    private static string NamingWith(params bool[] on)
    {
        var settings = (JsonObject)JsonNode.Parse(ProbeFixtures.Read(NamingFixture))!;
        for (var index = 0; index < RenameMembers.Length; index++)
        {
            Assert.True(settings.ContainsKey(RenameMembers[index]));
            settings[RenameMembers[index]] = on[index % on.Length];
        }

        return settings.ToJsonString();
    }

    [Fact]
    public void HardLinksOnAndRenamingOffAnswersAct()
    {
        var decision = ReflectOwnedPlanner.Decide(
            ProbeFixtures.Read(MediaManagementFixture), NamingWith(false));

        Assert.True(decision.Act);
        Assert.Null(decision.Reason);
    }

    [Fact]
    public void HardLinksOffAnswersSkipped()
    {
        var settings = (JsonObject)JsonNode.Parse(ProbeFixtures.Read(MediaManagementFixture))!;
        Assert.True(settings[ReflectOwnedPlanner.HardLinkSetting]!.GetValue<bool>());
        settings[ReflectOwnedPlanner.HardLinkSetting] = false;

        var decision = ReflectOwnedPlanner.Decide(settings.ToJsonString(), NamingWith(false));

        Assert.False(decision.Act);
        Assert.Equal(ReflectOwnedSkipReason.HardLinksOff, decision.Reason);
    }

    // Stricter than the measured default. Acting on a setting nobody read copies every matched file
    // in full with no error.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"copyUsingHardlinks":null}""")]
    [InlineData("""{"copyUsingHardlinks":"true"}""")]
    [InlineData("""{"copyUsingHardlinks":1}""")]
    [InlineData("""{"copyUsingHardLinks":true}""")]
    public void AnAbsentOrUnreadableSettingAnswersSkippedAndNotAct(string? body)
    {
        var decision = ReflectOwnedPlanner.Decide(body, NamingWith(false));

        Assert.False(decision.Act);
        Assert.Equal(ReflectOwnedSkipReason.HardLinkSettingUnreadable, decision.Reason);
    }

    // The instance states its renaming under two members, one per kind of entry it holds. Either of
    // them renames the file this product linked, so either of them refuses.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void EitherRenamingMemberOnSkips(bool movies, bool scenes)
    {
        var settings = (JsonObject)JsonNode.Parse(ProbeFixtures.Read(NamingFixture))!;
        settings["renameMovies"] = movies;
        settings["renameScenes"] = scenes;

        var decision = ReflectOwnedPlanner.Decide(
            ProbeFixtures.Read(MediaManagementFixture), settings.ToJsonString());

        Assert.False(decision.Act);
        Assert.Equal(ReflectOwnedSkipReason.RenamingOn, decision.Reason);
    }

    // A naming body nobody could read is its own outcome and is never folded into the off case.
    // Acting on a setting nobody read is how a silent reorganisation happens.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"renameMovies":false,"renameScenes":null}""")]
    [InlineData("""{"renameMovies":"false","renameScenes":"false"}""")]
    [InlineData("""{"renameMovies":0,"renameScenes":0}""")]
    [InlineData("""{"RenameMovies":false,"RenameScenes":false}""")]
    public void AnUnreadableNamingBodyAnswersItsOwnReason(string? body)
    {
        var decision = ReflectOwnedPlanner.Decide(ProbeFixtures.Read(MediaManagementFixture), body);

        Assert.False(decision.Act);
        Assert.Equal(ReflectOwnedSkipReason.RenameSettingUnreadable, decision.Reason);
    }

    // Two refusals must not read as one. The hard-link reading answers first, so an instance failing
    // both reports what it reported before the naming reading existed.
    [Fact]
    public void AnInstanceFailingBothReadingsReportsTheHardLinkReason()
    {
        var decision = ReflectOwnedPlanner.Decide(
            """{"copyUsingHardlinks":false}""", NamingWith(true));

        Assert.False(decision.Act);
        Assert.Equal(ReflectOwnedSkipReason.HardLinksOff, decision.Reason);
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
        Func<OwnedFilePlacement, CancellationToken, Task<WhisparrResponse?>> readFile,
        CancellationToken ct)
    {
        var entries = new JsonArray();
        var left = 0;
        await foreach (var batch in ReflectOwnedPlanner
            .ComposedFilesAsync(
                instanceFolder, identified, instanceRoots, readFile, ct)
            .ConfigureAwait(false))
        {
            left += batch.LeftUnderAnotherRoot;
            foreach (var entry in batch.Entries ?? [])
            {
                entries.Add(entry!.DeepClone());
            }
        }

        return new PlannedFiles(entries.Count == 0 ? null : entries, left);
    }

    // The instance answers a reading with the row it was asked about, carrying the quality it read
    // off the whole path. Zero is what it answers where it read none.
    private static string Read(OwnedFilePlacement file, int qualityId)
        => new JsonArray(new JsonObject
        {
            ["path"] = file.Path,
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
            FilesRefused: 15);

        var total = first.Plus(first);

        Assert.Equal(
            [2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30],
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
            ReflectOwnedRunOutcome.Completed, 0, 0, RootsWithNoTree: ["/data"]);

        var total = refused.Plus(refused).Plus(
            new ReflectOwnedRun(
                ReflectOwnedRunOutcome.Completed, 0, 0, RootsWithNoTree: ["/data2"]));

        Assert.Equal(["/data", "/data2"], total.RootsWithNoTree!.Order(StringComparer.Ordinal));
    }
}
