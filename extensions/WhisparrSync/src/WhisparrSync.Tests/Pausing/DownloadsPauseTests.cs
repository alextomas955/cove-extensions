using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Pausing;

// Whisparr starts a download by itself after it reads the feeds of its indexers, and after it searches
// them. The harness starts it with an interval of 30 minutes.
public sealed class DownloadsPauseTests
{
    private const string Harbour = "Harbour Index";

    private const string Meadow = "Meadow Index";

    private const string Quarry = "Quarry Index";

    private const string BothWrites = "PUT indexer/bulk, PUT config/indexer";

    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task APauseTurnsBothOffAndAResumePutsBackExactlyWhatWasOn()
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsIndexer(Quarry, searchesByItself: false);
        host.Whisparr.IndexerSettings["laterSetting"] = "kept";
        var (settings, indexers) = (host.Whisparr.IndexerSettings.DeepClone(), host.Whisparr.Indexers.DeepClone());

        Assert.Equal(
            new(DownloadsPauseState.Running, null, true, true, false, RefusalKind.None),
            await ReadAsync(host));

        var paused = await PressAsync(host, "pause");

        Assert.Equal(DownloadsPauseOutcome.Done, paused.Outcome);
        Assert.Equal(
            new(DownloadsPauseState.Paused, Now, false, false, false, RefusalKind.None),
            paused.Pause);
        Assert.Equal(BothWrites, WritesOf(host));
        Assert.Equal("""{"ids":[1,2],"enableAutomaticSearch":false}""", Sorted(host.Whisparr.Writes[0].Json!));
        settings["rssSyncInterval"] = 0;
        AssertSame(settings, host.Whisparr.IndexerSettings);
        Assert.Equal([false, false, false], Searches(host));

        host.Whisparr.Forget();
        var resumed = await PressAsync(host, "resume");

        Assert.Equal(DownloadsPauseOutcome.Done, resumed.Outcome);
        Assert.Equal(
            new(DownloadsPauseState.Running, null, true, true, false, RefusalKind.None),
            resumed.Pause);
        settings["rssSyncInterval"] = 30;
        AssertSame(settings, host.Whisparr.IndexerSettings);
        AssertSame(indexers, host.Whisparr.Indexers);
        Assert.Null(await RecordedAsync(host));
    }

    // The stored record is the same after both presses. A second press that took "nothing changed" for
    // "nothing stored" would never send the writes.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondPauseSendsBothWritesWhereTheFirstLostThem(bool afterWork)
    {
        await using var host = await StartAsync();
        Losing(host, HttpMethod.Put, "", afterWork);

        var first = await PressAsync(host, "pause");

        Assert.Equal(BothWrites, WritesOf(host));
        Assert.Equal(afterWork ? DownloadsPauseOutcome.Done : DownloadsPauseOutcome.NotAnswered, first.Outcome);
        Assert.Equal(
            (afterWork ? DownloadsPauseState.Paused : DownloadsPauseState.PartlyPaused, Now),
            (first.Pause.State, first.Pause.PausedAtUtc));
        AssertRecorded(30, [1, 2], await RecordedAsync(host));

        Answering(host);
        host.Clock.Advance(TimeSpan.FromHours(1));
        var second = await PressAsync(host, "pause");

        Assert.Equal(afterWork ? "" : BothWrites, WritesOf(host));
        Assert.Equal(DownloadsPauseOutcome.Done, second.Outcome);
        Assert.Equal((DownloadsPauseState.Paused, Now), (second.Pause.State, second.Pause.PausedAtUtc));
        AssertRecorded(30, [1, 2], await RecordedAsync(host));
    }

    // The interval that the first press set to zero must not take the place of the user's own.
    [Theory]
    [InlineData("config/indexer", HttpStatusCode.BadRequest, DownloadsPauseOutcome.Refused)]
    [InlineData("indexer/bulk", HttpStatusCode.BadRequest, DownloadsPauseOutcome.Refused)]
    [InlineData("config/indexer", HttpStatusCode.BadGateway, DownloadsPauseOutcome.NotAnswered)]
    [InlineData("indexer/bulk", HttpStatusCode.BadGateway, DownloadsPauseOutcome.NotAnswered)]
    public async Task APauseThatWhisparrTookInPartIsFinishedByTheNextPressAndUndoneInFull(
        string route, HttpStatusCode status, DownloadsPauseOutcome outcome)
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Put, route) ? WhisparrDouble.Json(status, "[]") : null;

        var first = await PressAsync(host, "pause");

        var intervalIsOff = route == "indexer/bulk";
        Assert.Equal(outcome, first.Outcome);
        Assert.Equal(
            (DownloadsPauseState.PartlyPaused, !intervalIsOff, intervalIsOff),
            (first.Pause.State, first.Pause.ReadsNewReleases, first.Pause.SearchesAutomatically));

        Answering(host);
        var second = await PressAsync(host, "pause");

        Assert.Equal((DownloadsPauseOutcome.Done, DownloadsPauseState.Paused), (second.Outcome, second.Pause.State));
        Assert.Equal("PUT " + route, WritesOf(host));
        AssertRecorded(30, [1, 2], await RecordedAsync(host));

        await PressAsync(host, "resume");

        Assert.Equal(30, Interval(host));
        Assert.Equal([true, true], Searches(host));
    }

    // Nothing is off, so a record would only refuse the user's searches.
    [Fact]
    public async Task APauseThatWhisparrRefusesInFullLeavesNoPauseBehind()
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var answered = await PressAsync(host, "pause");

        Assert.Equal((DownloadsPauseOutcome.Refused, DownloadsPauseState.Running), (answered.Outcome, answered.Pause.State));
        Assert.Null(await RecordedAsync(host));
    }

    // Prowlarr turns the search on again at a full sync, and adds an indexer with it on.
    [Fact]
    public async Task AnIndexerThatSearchesAgainMakesThePausePartialAndTheNextPressTakesItIn()
    {
        await using var host = await StartAsync();
        await PressAsync(host, "pause");
        host.Whisparr.Indexers.RemoveAt(1);
        host.Whisparr.Indexers[0]!["enableAutomaticSearch"] = true;
        host.Whisparr.HoldsIndexer(Quarry);

        var read = await ReadAsync(host);

        Assert.Equal(
            (DownloadsPauseState.PartlyPaused, false, true),
            (read.State, read.ReadsNewReleases, read.SearchesAutomatically));

        Assert.Equal(DownloadsPauseState.Paused, (await PressAsync(host, "pause")).Pause.State);
        AssertRecorded(30, [1, 2], await RecordedAsync(host));
        Assert.Equal(DownloadsPauseOutcome.Done, (await PressAsync(host, "resume")).Outcome);
        Assert.Equal([true, true], Searches(host));
    }

    // The page explains why Prowlarr ends a pause before Prowlarr has done it, so the indexer counts
    // while it does not search.
    [Theory]
    [InlineData("Lantern Index (Prowlarr)", true)]
    [InlineData("Lantern (Prowlarr) Index", false)]
    public async Task AnIndexerFromProwlarrIsKnownByTheEndOfItsName(string name, bool isFromProwlarr)
    {
        await using var host = await StartAsync();
        host.Whisparr.HoldsIndexer(name, searchesByItself: false);

        foreach (var view in new[] { await ReadAsync(host), (await PressAsync(host, "pause")).Pause })
        {
            Assert.Equal(isFromProwlarr, view.HasProwlarrIndexer);
        }
    }

    [Theory]
    [InlineData("config/indexer")]
    [InlineData("indexer/bulk")]
    public async Task AResumeThatWhisparrTookInPartKeepsTheRecordAndTheNextPressFinishesIt(string route)
    {
        await using var host = await StartAsync();
        await PressAsync(host, "pause");
        Losing(host, HttpMethod.Put, route, afterWork: false);

        var first = await PressAsync(host, "resume");

        Assert.Equal(
            (DownloadsPauseOutcome.NotAnswered, DownloadsPauseState.PartlyPaused), (first.Outcome, first.Pause.State));
        AssertRecorded(30, [1, 2], await RecordedAsync(host));

        Answering(host);
        var second = await PressAsync(host, "resume");

        Assert.Equal((DownloadsPauseOutcome.Done, DownloadsPauseState.Running), (second.Outcome, second.Pause.State));
        Assert.Equal("PUT " + route, WritesOf(host));
        Assert.Equal(30, Interval(host));
        Assert.Equal([true, true], Searches(host));
    }

    // The record stays where Whisparr does not say what its settings are after the writes.
    [Fact]
    public async Task AResumeThatIsNotReadBackKeepsTheRecord()
    {
        await using var host = await StartAsync();
        await PressAsync(host, "pause");
        host.Whisparr.Forget();
        host.Whisparr.AnswersAfterAWrite("indexer", WhisparrDouble.Error);

        var answered = await PressAsync(host, "resume");

        Assert.Equal((DownloadsPauseOutcome.NotAnswered, DownloadsPauseState.NotRead), (answered.Outcome, answered.Pause.State));
        AssertRecorded(30, [1, 2], await RecordedAsync(host));
    }

    [Fact]
    public async Task AnIntervalThatTheUserSetDuringThePauseStays()
    {
        await using var host = await StartAsync();
        await PressAsync(host, "pause");
        host.Whisparr.IndexerSettings["rssSyncInterval"] = 60;

        Assert.Equal(DownloadsPauseOutcome.Done, (await PressAsync(host, "resume")).Outcome);

        Assert.Equal(60, Interval(host));
    }

    // Cove does not know the earlier interval, so it offers no resume and holds no pause.
    [Fact]
    public async Task SettingsThatTheUserTurnedOffInWhisparrAreNotAPauseOfCoves()
    {
        await using var host = await StartAsync();
        host.Whisparr.IndexerSettings["rssSyncInterval"] = 0;
        Assert.Equal(DownloadsPauseState.Running, (await ReadAsync(host)).State);
        foreach (var indexer in host.Whisparr.Indexers)
        {
            indexer!["enableAutomaticSearch"] = false;
        }

        Assert.Equal((DownloadsPauseState.OffInWhisparr, null), StateOf(await ReadAsync(host)));
        Assert.Equal((DownloadsPauseState.OffInWhisparr, null), StateOf((await PressAsync(host, "pause")).Pause));
        Assert.Equal(DownloadsPauseOutcome.NothingPaused, (await PressAsync(host, "resume")).Outcome);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Null(await RecordedAsync(host));

        static (DownloadsPauseState, DateTimeOffset?) StateOf(DownloadsPauseView view) => (view.State, view.PausedAtUtc);
    }

    // A pause that Cove holds must keep its resume, also after the last indexer was removed.
    [Theory]
    [InlineData(30, false, DownloadsPauseState.NoIndexers)]
    [InlineData(0, false, DownloadsPauseState.NoIndexers)]
    [InlineData(30, true, DownloadsPauseState.PartlyPaused)]
    [InlineData(0, true, DownloadsPauseState.Paused)]
    public async Task AWhisparrWithoutIndexersHasNothingToPauseButKeepsAPauseThatIsHeld(
        int interval, bool paused, DownloadsPauseState state)
    {
        await using var host = await StartAsync();
        if (paused)
        {
            await PressAsync(host, "pause");
        }

        host.Whisparr.Indexers.Clear();
        host.Whisparr.IndexerSettings["rssSyncInterval"] = interval;

        Assert.Equal(state, (await ReadAsync(host)).State);
    }

    [Theory]
    [InlineData("config/indexer", 500, "{}", DownloadsPauseOutcome.NotAnswered)]
    [InlineData("indexer", 500, "{}", DownloadsPauseOutcome.NotAnswered)]
    [InlineData("config/indexer", 200, "{}", DownloadsPauseOutcome.Refused)]
    [InlineData("indexer", 200, """[{"id":1,"name":"Harbour Index"}]""", DownloadsPauseOutcome.Refused)]
    public async Task WhereTheSettingsAreNotReadNoStateIsClaimedAndNothingIsSent(
        string route, int status, string body, DownloadsPauseOutcome outcome)
    {
        await using var host = await StartAsync();
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Answering = sent =>
            sent.Is(HttpMethod.Get, route) ? WhisparrDouble.Json((HttpStatusCode)status, body) : null;

        var read = await ReadAsync(host);
        var pressed = await PressAsync(host, "pause");

        Assert.Equal(
            new(DownloadsPauseState.NotRead, null, null, null, null, RefusalKind.InstanceRefused), read);
        Assert.Equal(new(outcome, read), pressed);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Null(await RecordedAsync(host));
    }

    [Fact]
    public async Task AWhisparrThatIsDownOrNotConnectedIsNotReadAndEachPressIsRefused()
    {
        await using var unconnected = await WhisparrSyncHost.StartAsync(connected: false);
        await using var down = await StartAsync();
        down.Whisparr.Unreachable = true;

        Assert.Equal(
            (DownloadsPauseState.NotRead, RefusalKind.NotConfigured),
            Reason(await ReadAsync(unconnected)));
        Assert.Equal(
            (DownloadsPauseState.NotRead, RefusalKind.DidNotReachWhisparr),
            Reason(await ReadAsync(down)));
        foreach (var host in new[] { unconnected, down })
        {
            using var refused = await host.PostRawAsync("downloads/pause");
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        }

        static (DownloadsPauseState, RefusalKind) Reason(DownloadsPauseView view) => (view.State, view.NotReadBecause);
    }

    // The same key brings the resume back.
    [Fact]
    public async Task APauseIsStillAnsweredWhileTheKeyIsClearedAndIsResumedOnceItIsBack()
    {
        await using var host = await StartAsync();
        await PressAsync(host, "pause");

        await SaveKeyAsync(KeyWriteSignal.Clear, null);

        Assert.Equal(
            new(DownloadsPauseState.NotRead, Now, null, null, null, RefusalKind.NotConfigured),
            await ReadAsync(host));

        await SaveKeyAsync(KeyWriteSignal.Replace, WhisparrDouble.ApiKey);

        Assert.Equal(DownloadsPauseOutcome.Done, (await PressAsync(host, "resume")).Outcome);
        Assert.Equal([true, true], Searches(host));

        Task SaveKeyAsync(KeyWriteSignal signal, string? key)
            => host.PutAsync<WhisparrSyncSettingsSaveResult>(
                "settings",
                new WhisparrSyncSettingsSaveRequest(
                    new WhisparrSyncConnectionSaveRequest(WhisparrDouble.Address, signal, key)));
    }

    [Fact]
    public async Task APauseOfAWhisparrThatBecameTooOldIsStillAnsweredAndIsResumedOnceItIsUpdated()
    {
        await using var host = await StartAsync();
        await PressAsync(host, "pause");
        await RunsAsync(WhisparrDouble.TooOldVersion);

        Assert.Equal(
            new(DownloadsPauseState.NotRead, Now, null, null, null, RefusalKind.NotConfigured),
            await ReadAsync(host));
        using (var refused = await host.PostRawAsync("downloads/resume"))
        {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        }

        Assert.Empty(host.Whisparr.Writes);
        Assert.NotNull(await RecordedAsync(host));

        await RunsAsync(WhisparrDouble.SupportedVersion);

        Assert.Equal(DownloadsPauseOutcome.Done, (await PressAsync(host, "resume")).Outcome);
        Assert.Equal([true, true], Searches(host));

        async Task RunsAsync(string version)
        {
            host.Whisparr.SystemStatus["version"] = version;
            await host.PostAsync<SetupCheckView>("setup/check");
            host.Whisparr.Forget();
        }
    }

    // Cove cannot tell whether the new address is the same Whisparr. This one has other settings, lacks
    // the second indexer and has one that Cove never turned off.
    [Fact]
    public async Task APauseMovesToANewAddressWhereAResumeTurnsOnOnlyWhatItRecorded()
    {
        await using var host = await StartAsync();
        await PressAsync(host, "pause");
        host.Whisparr.IndexerSettings["rssSyncInterval"] = 60;
        host.Whisparr.HoldsIndexer(Quarry, searchesByItself: false);
        host.Whisparr.Indexers.RemoveAt(1);

        await host.PutAsync<WhisparrSyncSettingsSaveResult>(
            "settings",
            new WhisparrSyncSettingsSaveRequest(
                new WhisparrSyncConnectionSaveRequest(
                    "http://whisparr:7000", KeyWriteSignal.Replace, WhisparrDouble.ApiKey)));

        var read = await ReadAsync(host);
        Assert.Equal((DownloadsPauseState.PartlyPaused, Now), (read.State, read.PausedAtUtc));

        host.Whisparr.Forget();
        Assert.Equal(DownloadsPauseOutcome.Done, (await PressAsync(host, "resume")).Outcome);

        Assert.Equal("PUT indexer/bulk", WritesOf(host));
        Assert.Equal(60, Interval(host));
        Assert.Equal([true, false], Searches(host));
        Assert.Null(await RecordedAsync(host));
    }

    // The record would belong to another Whisparr, so nothing may be turned off that it does not name.
    [Fact]
    public async Task AnAddressSavedWhileWhisparrAnswersStopsThePause()
    {
        await using var host = await StartAsync();
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "indexer")
            ? host.MoveConnectionAsync("http://elsewhere:6969")
            : Task.CompletedTask;

        Assert.Equal(DownloadsPauseOutcome.NotStored, (await PressAsync(host, "pause")).Outcome);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Cove answers a blob it cannot read with the defaults and does not store over it.
    [Fact]
    public async Task APauseThatCannotBeStoredIsNotSent()
    {
        await using var host = await StartAsync();
        await host.StoreBlobAsync("""{"Connection":"not a connection"}""");

        Assert.Equal(DownloadsPauseOutcome.NotStored, (await PressAsync(host, "pause")).Outcome);
        Assert.Empty(host.Whisparr.Writes);
    }

    // A browser that leaves the page after the first write would else leave the feeds on.
    [Fact]
    public async Task APauseThatTheBrowserLeavesIsFinished()
    {
        await using var host = await StartAsync();
        await host.GetAsync<SetupCheckView>("setup");
        using var left = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Put, "indexer/bulk") ? left.CancelAsync() : Task.CompletedTask;

        await host.RunRouteAsync("downloads/pause", new { }, new { }, left.Token);

        Assert.Equal(0, Interval(host));
        Assert.Equal([false, false], Searches(host));
        AssertRecorded(30, [1, 2], await RecordedAsync(host));
    }

    // A resume that ran inside the pause would find everything still on and drop the record. The pause
    // would then turn it off with nothing left to put it back.
    [Fact]
    public async Task AResumePressedDuringAPauseWaitsForIt()
    {
        await using var host = await StartAsync();
        await host.GetAsync<SetupCheckView>("setup");
        Task<DownloadsPauseResult>? resumed = null;
        host.Whisparr.Arriving = async sent =>
        {
            if (resumed is null && sent.Is(HttpMethod.Put, "indexer/bulk"))
            {
                resumed = PressAsync(host, "resume");
                await Task.WhenAny(resumed, Task.Delay(TimeSpan.FromSeconds(1), Ct));
            }
        };

        await PressAsync(host, "pause");

        Assert.Equal(DownloadsPauseState.Running, (await resumed!).Pause.State);
        Assert.Equal(30, Interval(host));
        Assert.Equal([true, true], Searches(host));
        Assert.Null(await RecordedAsync(host));
    }

    // The pages read the setup, and a reading is held for a while.
    [Fact]
    public async Task ThePagesAreToldAtOnce()
    {
        await using var host = await StartAsync();
        Assert.False((await host.GetAsync<SetupCheckView>("setup")).DownloadsPaused);

        await PressAsync(host, "pause");
        Assert.True((await host.GetAsync<SetupCheckView>("setup")).DownloadsPaused);

        await PressAsync(host, "resume");
        Assert.False((await host.GetAsync<SetupCheckView>("setup")).DownloadsPaused);
    }

    // The pause itself causes the warning. Every other problem is still the user's to solve.
    [Fact]
    public async Task WhisparrsWarningAboutThePauseIsLeftOutWhileItLasts()
    {
        const string wiki = "https://wiki.servarr.com/whisparr/system#";
        await using var host = await StartAsync();
        Warn("no-indexers-available-with-automatic-search-enabled-whisparr-will-not-provide-any-automatic-search-results");
        Warn("no-indexers-available-with-interactive-search-enabled");
        Assert.Equal(2, (await host.GetAsync<WhisparrHealthView>("whisparr-health")).Messages.Count);

        await PressAsync(host, "pause");

        Assert.Equal(
            wiki + "no-indexers-available-with-interactive-search-enabled",
            Assert.Single((await host.GetAsync<WhisparrHealthView>("whisparr-health")).Messages).WikiUrl);

        void Warn(string about) => host.Whisparr.Health.Add(new JsonObject
        {
            ["source"] = "IndexerSearchCheck",
            ["type"] = "warning",
            ["message"] = "An example warning",
            ["wikiUrl"] = wiki + about,
        });
    }

    [Fact]
    public async Task TheKeyOfAnIndexerIsNeitherAnsweredNorLoggedNorStored()
    {
        await using var host = await StartAsync();

        using var answered = await host.PostRawAsync("downloads/pause");

        Assert.DoesNotContain(
            WhisparrDouble.IndexerKey, await answered.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.DoesNotContain(WhisparrDouble.IndexerKey, (await host.StoredBlobAsync())!, StringComparison.Ordinal);
        Assert.DoesNotContain(
            host.Log.Lines, line => line.ToString().Contains(WhisparrDouble.IndexerKey, StringComparison.Ordinal));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        host.Whisparr.HoldsIndexer(Harbour);
        host.Whisparr.HoldsIndexer(Meadow);
        return host;
    }

    private static Task<DownloadsPauseView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<DownloadsPauseView>("downloads/pause");

    private static Task<DownloadsPauseResult> PressAsync(WhisparrSyncHost host, string verb)
        => host.PostAsync<DownloadsPauseResult>("downloads/" + verb);

    private static async Task<DownloadsTurnedOff?> RecordedAsync(WhisparrSyncHost host)
        => (await host.StoredOptionsAsync()).Connection?.DownloadsTurnedOff;

    private static void AssertRecorded(int interval, int[] indexers, DownloadsTurnedOff? recorded)
    {
        Assert.Equal((Now, interval), (recorded!.PausedAtUtc, recorded.RssSyncInterval));
        Assert.Equal(indexers, recorded.IndexerIds);
    }

    private static void Losing(WhisparrSyncHost host, HttpMethod method, string route, bool afterWork)
    {
        Func<SentRequest, HttpResponseMessage?> losing = sent =>
            sent.Method == method && sent.Route.StartsWith(route, StringComparison.Ordinal) ? WhisparrDouble.Lost() : null;
        if (afterWork)
        {
            host.Whisparr.AnsweringAfter = losing;
        }
        else
        {
            host.Whisparr.Answering = losing;
        }
    }

    private static void Answering(WhisparrSyncHost host)
    {
        host.Whisparr.Answering = null;
        host.Whisparr.AnsweringAfter = null;
        host.Whisparr.Forget();
    }

    private static string WritesOf(WhisparrSyncHost host)
        => string.Join(", ", host.Whisparr.Writes.Select(sent => sent.ToString()));

    private static int Interval(WhisparrSyncHost host)
        => host.Whisparr.IndexerSettings["rssSyncInterval"]!.GetValue<int>();

    private static IEnumerable<bool> Searches(WhisparrSyncHost host)
        => host.Whisparr.Indexers.Select(indexer => indexer!["enableAutomaticSearch"]!.GetValue<bool>());

    private static string Sorted(JsonNode body)
        => new JsonObject
        {
            ["ids"] = body["ids"]!.DeepClone(),
            ["enableAutomaticSearch"] = body["enableAutomaticSearch"]!.DeepClone(),
        }.ToJsonString();

    private static void AssertSame(JsonNode expected, JsonNode held)
        => Assert.True(JsonNode.DeepEquals(expected, held), held.ToJsonString());
}
