using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// Whisparr hides a performer a scene brings with it. "Link my files" shows the ones the setting names,
// and reads their details. The studio has one scene Cove has and one it does not. Performers 1, 2 and 3
// are hidden, and performer 4, credited on the scene Cove has, is shown.
public sealed class PerformerListingTests
{
    private const string NotEvery =
        "Cove could not list every performer in Whisparr. The next Link my files run tries again.";

    [Theory]
    [InlineData(PerformersInWhisparr.InScenesYouOwn, "1 2", "0 imported by Whisparr, 2 performers listed in Whisparr.")]
    [InlineData(PerformersInWhisparr.InEveryScene, "1 2 3", "0 imported by Whisparr, 3 performers listed in Whisparr.")]
    [InlineData(PerformersInWhisparr.HiddenByWhisparr, "", "0 imported by Whisparr.")]
    public async Task EachChoiceListsAndRefreshesOnlyTheHiddenPerformersItCovers(
        PerformersInWhisparr choice, string listed, string said)
    {
        await using var host = await StartAsync(choice);

        Assert.Equal(said, (await host.LinkEntityAsync()).Summaries[^1]);

        Assert.Equal(listed.Length == 0 ? [] : [listed], Listed(host));
        Assert.Equal(Listed(host), Refreshed(host));
        Assert.All(host.Whisparr.Performers, performer => Assert.False(performer["monitored"]!.GetValue<bool>()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhereTheScenesOfTheStudioAreNotReadNoPerformerIsListedAndTheRunSaysSo(bool lost)
    {
        await using var host = await StartAsync(PerformersInWhisparr.InEveryScene);
        host.Whisparr.Answering = sent => (sent.Route.EndsWith("/works", StringComparison.Ordinal), lost) switch
        {
            (true, true) => WhisparrDouble.Lost(),
            (true, false) => WhisparrDouble.Error(),
            _ => null,
        };

        Assert.Equal(NotEvery, (await host.LinkEntityAsync()).Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
    }

    // What Whisparr refuses is not taken for listed, and the next run tries it again.
    [Fact]
    public async Task APerformerWhisparrRefusedToShowIsTriedAgainByTheNextRun()
    {
        await using var host = await StartAsync(PerformersInWhisparr.InScenesYouOwn);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Put, "performer/editor")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;
        Assert.Equal(NotEvery, (await host.LinkEntityAsync()).Summaries[^1]);
        host.Whisparr.Answering = null;
        host.Whisparr.Forget();

        await host.LinkEntityAsync();

        Assert.Equal(["1 2"], Listed(host));
    }

    // Whisparr counts every scene of each performer it shows before it answers, so one write that names
    // all of them outlives its time limit on a studio of hundreds. Performer 4 is in the first read.
    [Theory]
    [InlineData(2, 25, 2, "1|2 3")]
    [InlineData(500, 2, 1, "1 2|3")]
    public async Task PerformersAreReadAndShownAFewAtATime(int inOneRead, int inOneWrite, int reads, string listed)
    {
        await using var host = await StartAsync(
            PerformersInWhisparr.InEveryScene,
            sizes: new LinkingSizes { PerformersInOneRead = inOneRead, PerformersInOneWrite = inOneWrite });

        Assert.Equal(
            "0 imported by Whisparr, 3 performers listed in Whisparr.", (await host.LinkEntityAsync()).Summaries[^1]);

        Assert.Equal(reads, host.Whisparr.Requests.Count(sent => sent.Route == "performer/list"));
        Assert.Equal(listed.Split('|'), Listed(host));
        Assert.Equal(Listed(host), Refreshed(host));
    }

    // Performer 4 was shown at the first run, so whoever hides it afterwards is the user too.
    [Fact]
    public async Task APerformerAPersonHidStaysHiddenUntilWhisparrMakesItAnew()
    {
        await using var host = await StartAsync(PerformersInWhisparr.InEveryScene);
        await host.LinkEntityAsync();
        foreach (var performer in host.Whisparr.Performers)
        {
            performer["visibility"] = "hidden";
        }

        host.Whisparr.Forget();
        await host.LinkEntityAsync();
        Assert.Empty(Listed(host));

        host.Whisparr.Performers.RemoveAll(performer => Named(performer) == "1");
        Hides(host, 1);
        await host.LinkEntityAsync();
        Assert.Equal(["1"], Listed(host));
    }

    // The wake runs no pass, which lists the performers of a delivery as well.
    [Theory]
    [InlineData(PerformersInWhisparr.InScenesYouOwn, "1 2")]
    [InlineData(PerformersInWhisparr.InEveryScene, "1 2")]
    [InlineData(PerformersInWhisparr.HiddenByWhisparr, "")]
    public async Task AnImportedSceneListsItsHiddenPerformersUnlessTheyAreLeftHidden(
        PerformersInWhisparr choice, string listed)
    {
        await using var host = await StartAsync(choice, new MovableClock(DateTimeOffset.UtcNow));
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, ExampleLibrary.OwnedScene);

        await worker.WakeAsync();

        Assert.Equal(listed.Length == 0 ? [] : [listed], Listed(host));
    }

    // A Whisparr from before the lookup answers it with every scene it holds. It took the address of a
    // supported one, and no setup check has read it yet.
    [Fact]
    public async Task AWhisparrThatIsTooOldIsAskedForNoSceneAndListsNoPerformer()
    {
        await using var host = await StartAsync(
            PerformersInWhisparr.InEveryScene, new MovableClock(DateTimeOffset.UtcNow));
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        host.Whisparr.SystemStatus["version"] = "5.0.0.581";
        await DeliverAsync(host, ExampleLibrary.OwnedScene);

        await worker.WakeAsync();

        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Query("foreignId") is not null);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AWhisparrThatStopsAnsweringIsNotAskedAboutTheRestOfTheImportedScenes()
    {
        await using var host = await StartAsync(
            PerformersInWhisparr.InScenesYouOwn, new MovableClock(DateTimeOffset.UtcNow));
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, ExampleLibrary.OwnedScene);
        await DeliverAsync(host, ExampleLibrary.OtherScene);
        host.Whisparr.Answering = sent => sent.Query("foreignId") is null
            ? null
            : WhisparrDouble.Lost();

        await worker.WakeAsync();

        Assert.Single(host.Whisparr.Requests.Select(sent => sent.Query("foreignId")).OfType<string>().Distinct());
        Assert.Empty(host.Whisparr.Writes);
    }

    // Only the pass notes the older scene, so a mark moved past it would leave its performer hidden.
    [Theory]
    [InlineData("GET", "movie")]
    [InlineData("POST", "performer/list")]
    [InlineData("PUT", "performer/editor")]
    public async Task APassWhosePerformersWhisparrDidNotAnswerForListsThemAtTheNextOne(string method, string route)
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await StartAsync(PerformersInWhisparr.InScenesYouOwn, clock);
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        Imports(host, ExampleLibrary.OtherScene, clock.GetUtcNow());
        Imports(host, ExampleLibrary.OwnedScene, clock.GetUtcNow().AddMinutes(1));
        host.Whisparr.LosesTheConnectionOn(new HttpMethod(method), route);
        await worker.PassAsync();
        Assert.Equal(2, (await host.FilesAsync()).Count(file => file.Path.Contains("/arrived/", StringComparison.Ordinal)));

        host.Whisparr.Answering = null;
        host.Whisparr.Forget();
        await worker.PassAsync();

        Assert.Equal(["1 2 3"], Listed(host));
    }

    // A mark that stayed would have every pass read the history since then again until the update.
    [Fact]
    public async Task APassOverAWhisparrThatIsTooOldImportsTheFilesAndMovesItsMark()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await StartAsync(PerformersInWhisparr.InScenesYouOwn, clock);
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        host.Whisparr.SystemStatus["version"] = "5.0.0.581";
        // Whisparr states a whole second.
        var importedAt = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().AddMinutes(1).ToUnixTimeSeconds());
        Imports(host, ExampleLibrary.OwnedScene, importedAt);

        await worker.PassAsync();

        Assert.Single(await host.FilesAsync(), file => file.Path.Contains("/arrived/", StringComparison.Ordinal));
        Assert.Equal(importedAt, (await host.StoredOptionsAsync()).Connection?.BackstopWatermarkUtc);
        Assert.Empty(host.Whisparr.Writes);
    }

    private static async Task<WhisparrSyncHost> StartAsync(
        PerformersInWhisparr choice, TimeProvider? clock = null, LinkingSizes? sizes = null)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(
            clock, services => services.AddSingleton(sizes ?? new LinkingSizes()));
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { PerformersInWhisparr = choice });
        await host.Library.SceneAsync(
            ExampleLibrary.OwnedScene, await host.Library.StudioAsync(ExampleLibrary.Studio));
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.HoldsPerformer(Performer(4), monitored: false);
        Hides(host, 1);
        Hides(host, 2);
        Hides(host, 3);
        host.Whisparr.Holds(host.Whisparr.Knows(
            ExampleLibrary.OwnedScene, ExampleLibrary.Studio, [Performer(1), Performer(4), Performer(2)]));
        host.Whisparr.Holds(host.Whisparr.Knows(
            ExampleLibrary.OtherScene, ExampleLibrary.Studio, [Performer(2), Performer(3)]));
        await host.HoldSetupAsync();
        return host;
    }

    private static Task DeliverAsync(WhisparrSyncHost host, string scene)
        => host.DeliverTakenAsync(Imports(host, scene, host.Clock.GetUtcNow()));

    private static JsonObject Imports(WhisparrSyncHost host, string scene, DateTimeOffset at)
        => host.Whisparr.Downloads(scene, $"{WhisparrDouble.RootFolder}/arrived/{scene}.mp4", at);

    private static void Hides(WhisparrSyncHost host, int number)
        => host.Whisparr.HoldsPerformer(Performer(number), monitored: false)["visibility"] = "hidden";

    private static string Performer(int number)
        => "abcdefab-cdef-4abc-8def-abcdefabcde" + number.ToString(CultureInfo.InvariantCulture);

    private static string Named(JsonObject performer) => performer["foreignId"]!.GetValue<string>()[^1..];

    // The performers each write shows, by number.
    private static List<string> Listed(WhisparrSyncHost host)
        => InEach(host, sent => sent.Is(HttpMethod.Put, "performer/editor")
            && sent.Json!["visibility"]!.GetValue<string>() == "visible");

    private static List<string> Refreshed(WhisparrSyncHost host)
        => InEach(host, sent => sent.Route == "command"
            && sent.Json!["name"]!.GetValue<string>() == "RefreshPerformers");

    private static List<string> InEach(WhisparrSyncHost host, Func<SentRequest, bool> wanted)
        => [.. host.Whisparr.Writes.Where(wanted).Select(sent => string.Join(' ', sent.Json!["performerIds"]!.AsArray()
            .Select(id => Named(host.Whisparr.Performers.Single(row => row["id"]!.GetValue<int>() == id!.GetValue<int>())))
            .Order()))];
}
