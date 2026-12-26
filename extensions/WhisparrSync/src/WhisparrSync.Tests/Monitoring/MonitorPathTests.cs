using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Monitor, Unmonitor and the scope of one studio or performer, as each press reaches Whisparr.
public sealed class MonitorPathTests
{
    private const string Gate = "2026-09-03";

    private const string ReadStudio = "GET studio/" + ExampleLibrary.Studio;

    private const string ReadPerformer = "GET performer/" + ExampleLibrary.Performer;

    private static readonly object FutureScenes = new { scope = "futureScenes" };

    private static readonly object AllScenes = new { scope = "allScenes" };

    // The studio, the performer and the owned scene have one id in Cove, so an identity read from the
    // wrong table names something Whisparr knows. The body names four more, and none is sent.
    [Theory]
    [InlineData("studio", ExampleLibrary.Studio, MonitorScope.FutureScenes)]
    [InlineData("performer", ExampleLibrary.Performer, null)]
    public async Task MonitorAddsWhatWhisparrDoesNotHoldAndReadsItBack(
        string kind, string foreignId, MonitorScope? scope)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        var offeredFirst = host.Whisparr.HoldsQualityProfile("Offered first");
        host.Whisparr.QualityProfiles.Remove(offeredFirst);
        host.Whisparr.QualityProfiles.Insert(0, offeredFirst);

        var view = await host.PressEntityAsync(
            "monitor",
            new
            {
                scope = "futureScenes",
                foreignId = "00000000-0000-0000-0000-000000000000",
                remoteId = ExampleLibrary.OtherScene,
                studioId = 999,
                tvdbId = 3372,
            },
            kind);

        Assert.Equal(
            (kind, true, MonitorRefusalKind.None, scope),
            (view.Kind.ToString().ToLowerInvariant(), view.Monitored, view.Refusal, view.Scope));
        Assert.NotNull(view.JobId);
        Assert.Equal(
            [
                $"GET {kind}/{foreignId}",
                "GET qualityprofile",
                "GET rootfolder",
                $"POST {kind}",
                "POST command",
                $"GET {kind}/{foreignId}",
            ],
            Sent(host).Where(sent => sent != "GET filesystem"));

        var add = Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, kind)).Json!.AsObject();
        Assert.Equal(foreignId, add["foreignId"]!.GetValue<string>());
        Assert.Equal(offeredFirst["id"]!.GetValue<int>(), add["qualityProfileId"]!.GetValue<int>());
        Assert.Equal(WhisparrDouble.RootFolder, add["rootFolderPath"]!.GetValue<string>());
        Assert.Empty(add["tags"]!.AsArray());
        Assert.True(add["monitored"]!.GetValue<bool>());
        Assert.False(add["searchOnAdd"]!.GetValue<bool>());
        Assert.Equal(kind == "studio", add.ContainsKey("afterDate"));

        // Neither resource has this member, so Whisparr would take no notice of a search turned off in it.
        Assert.False(add.ContainsKey("addOptions"));
    }

    [Theory]
    [InlineData(MonitorScope.AllScenes, false)]
    [InlineData(MonitorScope.FutureScenes, false)]
    [InlineData(MonitorScope.AllScenes, true)]
    [InlineData(MonitorScope.FutureScenes, true)]
    public async Task AMonitorThatNamesNoScopeUsesTheSavedOne(MonitorScope saved, bool asSelection)
    {
        await using var host = await StartWithSavedScopeAsync(saved);

        if (asSelection)
        {
            await host.RunSelectionAsync("monitor", [1]);
        }
        else
        {
            await host.PressEntityAsync("monitor");
        }

        Assert.Equal(saved, (await host.ReadEntityAsync()).Scope);
    }

    [Fact]
    public async Task TheScopeARequestNamesIsUsedInPlaceOfTheSavedOne()
    {
        await using var host = await StartWithSavedScopeAsync(MonitorScope.AllScenes);

        await host.PressEntityAsync("monitor", FutureScenes);

        Assert.NotNull(host.Whisparr.Studios.Single()["afterDate"]);
    }

    public static TheoryData<string, MonitorRefusalKind> ReadBacks => new()
    {
        { "nothing", MonitorRefusalKind.InstanceDidNotReportTheChange },
        { "a failure", MonitorRefusalKind.InstanceDidNotReportTheChange },
        { "no answer", MonitorRefusalKind.InstanceDidNotReportTheChange },
        { "an answer that stops part way", MonitorRefusalKind.InstanceDidNotReportTheChange },
        { "an unmonitored studio", MonitorRefusalKind.InstanceDidNotReportTheChange },
        { "another scope", MonitorRefusalKind.InstanceDidNotReportTheChange },
        { "too long an answer", MonitorRefusalKind.AnswerTooLargeToRead },
    };

    // Whisparr accepted the add, so a sentence that says nothing was done would be wrong. What it says
    // of itself afterwards is the only evidence.
    [Theory]
    [MemberData(nameof(ReadBacks))]
    public async Task AnAddThatTheNextReadDoesNotShowIsNotReportedAsMonitored(
        string readBack, MonitorRefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.AnswersAfterAWrite("studio/" + ExampleLibrary.Studio, () => readBack switch
        {
            "nothing" => new HttpResponseMessage(HttpStatusCode.NotFound),
            "a failure" => WhisparrDouble.Error(),
            "no answer" => WhisparrDouble.Lost(),
            "an answer that stops part way" => WhisparrDouble.CutShort(),
            "too long an answer" => WhisparrDouble.TooLong(),
            "an unmonitored studio" => Changed("monitored", false),
            _ => Changed("afterDate", null),
        });

        var view = await host.PressEntityAsync("monitor", FutureScenes);

        Assert.Equal((refusal, false, null), (view.Refusal, view.Monitored, view.JobId));
        Assert.Single(host.Whisparr.Studios);
        Assert.Empty(host.Jobs.Enqueued);

        HttpResponseMessage? Changed(string member, JsonNode? value)
        {
            host.Whisparr.Studios[0][member] = value;
            return null;
        }
    }

    // The entity was added by somebody else after it was read. Whisparr answers with its own stack trace.
    [Fact]
    public async Task ARefusedAddIsReportedWithoutWhisparrsOwnWords()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Post, "performer"))
            {
                host.Whisparr.HoldsPerformer(ExampleLibrary.Performer);
            }

            return Task.CompletedTask;
        };

        var answered = await host.PostAsync<JsonObject>("entity/performer/1/monitor", AllScenes);

        Assert.Equal("instanceRefused", answered["refusal"]!.GetValue<string>());
        Assert.False(answered["monitored"]!.GetValue<bool>());
        Assert.DoesNotContain("constraint", answered.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    // The profile and the root of a held entity are its own, so neither list is read.
    [Theory]
    [InlineData(null, "futureScenes", MonitorScope.FutureScenes)]
    [InlineData(Gate, "allScenes", MonitorScope.AllScenes)]
    public async Task MonitorTurnsAHeldStudioOnAtTheScopeAskedForInOneWrite(
        string? afterDate, string asked, MonitorScope scope)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Studios[0]["afterDate"] = afterDate;

        var view = await host.PressEntityAsync("monitor", new { scope = asked });

        Assert.Equal((MonitorRefusalKind.None, true, scope), (view.Refusal, view.Monitored, view.Scope));
        Assert.Equal(
            [ReadStudio, "PUT studio/editor", ReadStudio, "POST command"], Sent(host));
        Assert.Equal(
            ["afterDate", "monitored", "searchOnAdd", "studioIds", "whisparrMonitorNewItems"],
            Members(host.Whisparr.Writes[0]));
        Assert.True(host.Whisparr.Studios[0]["whisparrMonitorNewItems"]!.GetValue<bool>());
    }

    // The date is the one the studio was monitored from, so a second press must not move it. The first
    // row is a studio that Track only added.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task MonitorAtTheScopeAStudioHasTurnsItOnAndKeepsItsDate(bool monitored, bool wantsNew)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);
        host.Whisparr.Studios[0]["whisparrMonitorNewItems"] = wantsNew;
        host.Whisparr.Studios[0]["afterDate"] = Gate;

        var view = await host.PressEntityAsync("monitor", FutureScenes);

        Assert.Equal(
            (MonitorRefusalKind.None, true, MonitorScope.FutureScenes), (view.Refusal, view.Monitored, view.Scope));
        Assert.Equal(
            ["monitored", "searchOnAdd", "studioIds", "whisparrMonitorNewItems"], Members(host.Whisparr.Writes[0]));
        Assert.Equal(Gate, host.Whisparr.Studios[0]["afterDate"]!.GetValue<string>());
        Assert.True(host.Whisparr.Studios[0]["whisparrMonitorNewItems"]!.GetValue<bool>());
        Assert.Contains("POST command", Sent(host));
    }

    // Whisparr adds the performers of a scene itself, unmonitored, and reads their scenes only when asked.
    [Fact]
    public async Task MonitorTurnsAHeldPerformerOnAndAsksForItsScenes()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);

        var view = await host.PressEntityAsync("monitor", FutureScenes, "performer");

        Assert.Equal((MonitorRefusalKind.None, true, null), (view.Refusal, view.Monitored, view.Scope));
        Assert.Equal(
            [ReadPerformer, "PUT performer/editor", ReadPerformer, "POST command"],
            Sent(host));
        var refresh = host.Whisparr.Writes[^1].Json!;
        Assert.Equal("RefreshPerformers", refresh["name"]!.GetValue<string>());
        Assert.Equal(
            [host.Whisparr.Performers[0]["id"]!.GetValue<int>()],
            refresh["performerIds"]!.AsArray().Select(id => id!.GetValue<int>()));
    }

    [Fact]
    public async Task MonitorOfAStudioThatIsAlreadyMonitoredAtThatScopeSendsNoWrite()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        var view = await host.PressEntityAsync("monitor", AllScenes);

        Assert.Equal((MonitorRefusalKind.None, true), (view.Refusal, view.Monitored));
        Assert.Equal([ReadStudio], Sent(host));
    }

    [Fact]
    public async Task ARefusedMonitorOfAHeldStudioIsReportedAndNothingMoreIsSent()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Put, "studio/editor")
            ? WhisparrDouble.Error()
            : null;

        var view = await host.PressEntityAsync("monitor", FutureScenes);

        Assert.Equal(MonitorRefusalKind.InstanceRefused, view.Refusal);
        Assert.Equal("PUT studio/editor", Sent(host)[^1]);
    }

    [Fact]
    public async Task AMonitorOfAHeldStudioThatTheNextReadDoesNotShowIsNotReportedAsMonitored()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.AnswersAfterAWrite(
            "studio/" + ExampleLibrary.Studio, () => new HttpResponseMessage(HttpStatusCode.NotFound));

        var view = await host.PressEntityAsync("monitor", FutureScenes);

        Assert.Equal(MonitorRefusalKind.InstanceDidNotReportTheChange, view.Refusal);
        Assert.Equal("PUT studio/editor", Assert.Single(host.Whisparr.Writes).ToString());
    }

    // Whisparr reads the scenes again each day, so a refresh that was not confirmed undoes nothing.
    [Fact]
    public async Task ARefreshThatGetsNoAnswerStillLeavesTheStudioReportedAsMonitored()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "command");

        var view = await host.PressEntityAsync("monitor", FutureScenes);

        Assert.Equal((MonitorRefusalKind.None, true), (view.Refusal, view.Monitored));
        Assert.Equal("POST command", Sent(host)[^1]);
    }

    // Whisparr can go off while a setup reading that passed is still held.
    [Theory]
    [InlineData("monitor", "GET config/metadatasource")]
    [InlineData("monitor", ReadStudio)]
    [InlineData("monitor", "GET qualityprofile", false)]
    [InlineData("monitor", "GET rootfolder", false)]
    [InlineData("monitor", "POST studio", false)]
    [InlineData("monitor", "POST studio", false, true)]
    [InlineData("monitor", "PUT studio/editor")]
    [InlineData("unmonitor", ReadStudio)]
    [InlineData("unmonitor", "PUT studio/editor")]
    [InlineData("scope", "PUT studio/editor")]
    [InlineData("search-all-monitored", "POST command")]
    [InlineData("add-all-missing", "GET config/metadatasource")]
    [InlineData("add-all-missing", "GET qualityprofile")]
    [InlineData("reflect-owned", "GET config/metadatasource")]
    public async Task APressThatGetsNoWholeAnswerSaysWhisparrWasNotReached(
        string verb, string request, bool held = true, bool stopsPartWay = false)
    {
        await using var host = await ExampleLibrary.StartAsync(held, monitored: verb != "monitor");
        host.Whisparr.MetadataSource["locked"] = false;
        await host.HoldSetupAsync();
        Func<HttpResponseMessage> failing = stopsPartWay ? WhisparrDouble.CutShort : WhisparrDouble.Lost;
        host.Whisparr.Answering = sent => sent.ToString() == request ? failing() : null;

        var answered = await host.PostAsync<JsonObject>("entity/studio/1/" + verb, FutureScenes);

        Assert.Equal("didNotReachWhisparr", answered["refusal"]!.GetValue<string>());
        Assert.Empty(host.Jobs.Enqueued);
    }

    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task UnmonitorTurnsBothFlagsOffAndAnswersNoScope(string kind)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var row = (kind == "studio" ? host.Whisparr.Studios : host.Whisparr.Performers)[0];
        row["afterDate"] = Gate;

        var view = await host.PressEntityAsync("unmonitor", kind: kind);

        Assert.Equal((MonitorRefusalKind.None, false, null), (view.Refusal, view.Monitored, view.Scope));
        Assert.Equal(
            $$"""{"{{kind}}Ids":[{{row["id"]}}],"monitored":false,"whisparrMonitorNewItems":false}""",
            Assert.Single(host.Whisparr.Writes).Body);
    }

    // The flag of a studio that Track only added is what has Whisparr read its scenes.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnmonitorOfAStudioThatIsNotMonitoredSendsNoWrite(bool tracked)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: tracked);
        if (tracked)
        {
            host.Whisparr.Studios[0]["whisparrMonitorNewItems"] = false;
        }

        var view = await host.PressEntityAsync("unmonitor");

        Assert.Equal(
            (MonitorRefusalKind.None, tracked, false), (view.Refusal, view.Present, view.Monitored));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The wider scope starts the run that marks the scenes Whisparr lists already. A studio that is not
    // monitored has no scope, and nothing to mark.
    [Theory]
    [InlineData(true, Gate, "allScenes", MonitorScope.AllScenes, true)]
    [InlineData(true, null, "futureScenes", MonitorScope.FutureScenes, false)]
    [InlineData(false, Gate, "allScenes", null, false)]
    public async Task AScopeChangeSetsTheDateAndLeavesMonitoringAsItIs(
        bool monitored, string? afterDate, string asked, MonitorScope? scope, bool starts)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);
        var row = host.Whisparr.Studios[0];
        row["afterDate"] = afterDate;

        var view = await host.PressEntityAsync("scope", new { scope = asked });

        Assert.Equal((MonitorRefusalKind.None, monitored, scope), (view.Refusal, view.Monitored, view.Scope));
        Assert.Equal(starts, view.JobId is not null);
        Assert.Equal(["afterDate", "searchOnAdd", "studioIds"], Members(Assert.Single(host.Whisparr.Writes)));
        Assert.Equal(monitored, row["monitored"]!.GetValue<bool>());
        Assert.Equal(asked == "futureScenes", row["afterDate"] is not null);
    }

    // Only a studio has the date a scope is kept in.
    [Theory]
    [InlineData("performer", "futureScenes")]
    [InlineData("tag", "futureScenes")]
    [InlineData("studio", null)]
    public async Task AScopeThatCannotBeSetIsABadRequestAndSendsNothing(string kind, string? scope)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        using var answered = await host.PostRawAsync($"entity/{kind}/1/scope", new { scope });

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    private static async Task<WhisparrSyncHost> StartWithSavedScopeAsync(MonitorScope saved)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { DefaultMonitorScope = saved });
        return host;
    }

    private static List<string> Sent(WhisparrSyncHost host)
        => [.. host.Whisparr.Requests.Select(sent => sent.ToString())];

    private static IEnumerable<string> Members(SentRequest write)
        => write.Json!.AsObject().Select(member => member.Key).Order();
}
