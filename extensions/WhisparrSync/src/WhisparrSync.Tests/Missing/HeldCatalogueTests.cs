using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

// Whisparr's list of a studio is held for a short time, so that a page turn does not read it again.
// Each case counts how many times Whisparr was asked for it.
public sealed class HeldCatalogueTests
{
    [Theory]
    [InlineData("", 59, 1)]
    [InlineData("", 61, 2)]
    [InlineData("?fresh=true", 0, 2)]
    public async Task TheListIsReadAgainAfterAMinuteOrWhereTheReaderAsksForIt(string query, int seconds, int reads)
    {
        var clock = new MovableClock(DateTimeOffset.UnixEpoch);
        await using var host = await StartAsync(clock);

        await PageAsync(host);
        clock.Advance(TimeSpan.FromSeconds(seconds));
        await PageAsync(host, query);

        Assert.Equal(reads, ReadsOf(host).Count());
    }

    // The list has the row numbers of one Whisparr, and a card action sends one of them. Behind one
    // reverse proxy two of them differ in the path alone.
    [Fact]
    public async Task AnotherWhisparrIsAskedForItsOwnList()
    {
        await using var host = await StartAsync();
        host.Whisparr.AnswersBelowAnyPath();

        foreach (var path in new[] { "/one", "/two" })
        {
            await host.MoveConnectionAsync(WhisparrDouble.Address + path);
            Assert.Single((await PageAsync(host)).Cards);
        }

        Assert.Equal(["/one", "/two"], ReadsOf(host).Select(sent => sent.Address.AbsolutePath[..4]));
    }

    // The page was reading the list when the reader stopped monitoring a scene in it. Held, that list
    // would show the scene as monitored for another minute.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task AListReadBeforeAChangeIsNotHeldAfterIt(bool changed, int reads)
    {
        await using var host = await StartAsync();
        await host.FinishSetupAsync();
        var works = host.Whisparr.HoldBack(HttpMethod.Get, $"studio/{ExampleLibrary.Studio}/works");

        var drawn = PageAsync(host);
        await works.Asked;
        if (changed)
        {
            var said = await host.PostAsync<MissingSceneActionResult>(
                $"entity/studio/1/missing/{ExampleLibrary.OtherScene}/unmonitor");
            Assert.Equal(MissingSceneState.Unmonitored, said.State);
        }

        host.Whisparr.Forget();
        works.Release();
        await drawn;
        var again = await PageAsync(host);

        Assert.Equal(reads - 1, ReadsOf(host).Count());
        Assert.Equal(
            changed ? MissingSceneState.Unmonitored : MissingSceneState.Monitored,
            Assert.Single(again.Cards).State);
    }

    // Asked again, Whisparr would send the same list, and Cove would read all of it to refuse it.
    [Fact]
    public async Task AListThatIsTooLongIsRefusedAndNotAskedForAgain()
    {
        await using var host = await StartAsync();
        var rows = string.Join(',', Enumerable.Range(0, WhisparrInstance.MaxCatalogueScenes + 1)
            .Select(at => $$"""{"foreignId":"s{{at}}"}"""));
        host.Whisparr.Answering = sent => IsRead(sent) ? WhisparrDouble.Json(HttpStatusCode.OK, $"[{rows}]") : null;

        foreach (var page in new[] { await PageAsync(host), await PageAsync(host) })
        {
            Assert.Equal(MissingRefusalKind.WhisparrCatalogueTooLarge, page.Refusal);
            Assert.Empty(page.Cards);
        }

        Assert.Single(ReadsOf(host));
    }

    private static async Task<WhisparrSyncHost> StartAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock);
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio));
        return host;
    }

    private static Task<MissingPageView> PageAsync(WhisparrSyncHost host, string query = "")
        => host.GetAsync<MissingPageView>("entity/studio/1/missing" + query);

    private static IEnumerable<SentRequest> ReadsOf(WhisparrSyncHost host) => host.Whisparr.Requests.Where(IsRead);

    private static bool IsRead(SentRequest sent) => sent.Address.AbsolutePath.EndsWith("/works", StringComparison.Ordinal);
}
