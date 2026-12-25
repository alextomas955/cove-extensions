using System.Net;
using System.Text.Json;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The recorded instance answered one row for the probe's stash id, and none for its upper-case
// spelling.
public sealed class SceneExclusionLookupTests
{
    private const string FixtureName = "whisparr-v5-5.0.0.320-exclusions.json";
    private const string ProbeForeignId = "6e98a08b-c904-4f71-b45c-598d522d0ed9";
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OneSceneIsAskedForByItsStashIdAndAnswersTheRowsOwnId()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, $"[{ProbeRow()}]");
        using var http = new HttpClient(handler);

        var lookup = await TestWhisparrClient.Over(http, handler)
            .FindSceneExclusionAsync(ProbeForeignId, TestCt);

        Assert.Equal($"/api/v5/exclusions?stashId={ProbeForeignId}", Assert.Single(handler.Targets));
        // The recorded row carries the reason Whisparr writes for a scene older than the studio's date.
        Assert.Equal(new SceneExclusionLookup(true, 1, ByDateGate: true), lookup);
    }

    [Theory]
    [InlineData("performerAfterDate", true)]
    [InlineData("manual", false)]
    [InlineData("duringDelete", false)]
    [InlineData("studioExclusion", false)]
    public async Task OnlyAReasonNamingTheReleaseDateIsADateGate(string reason, bool byDateGate)
    {
        var handler = BodyRecordingHandler.Answering(
            HttpStatusCode.OK, $$"""[{"id":7,"foreignId":"{{ProbeForeignId}}","reason":"{{reason}}"}]""");
        using var http = new HttpClient(handler);

        var lookup = await TestWhisparrClient.Over(http, handler)
            .FindSceneExclusionAsync(ProbeForeignId, TestCt);

        Assert.Equal(7, lookup.ExclusionId);
        Assert.Equal(byDateGate, lookup.ByDateGate);
    }

    [Fact]
    public async Task AnEmptyAnswerNamesNoExclusion()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        using var http = new HttpClient(handler);

        var lookup = await TestWhisparrClient.Over(http, handler)
            .FindSceneExclusionAsync(ProbeForeignId, TestCt);

        Assert.Equal(SceneExclusionLookup.NamesNoExclusion, lookup);
    }

    // Not "no exclusion": a caller told that sends the add the exclusion was there to stop.
    [Theory]
    [InlineData(HttpStatusCode.NotFound, "[]")]
    [InlineData(HttpStatusCode.Unauthorized, "[]")]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.OK, "<!doctype html><html></html>")]
    public async Task AnAnswerThatCannotBeReadEstablishesNothing(HttpStatusCode status, string body)
    {
        var handler = BodyRecordingHandler.Answering(status, body);
        using var http = new HttpClient(handler);

        var lookup = await TestWhisparrClient.Over(http, handler)
            .FindSceneExclusionAsync(ProbeForeignId, TestCt);

        Assert.Equal(SceneExclusionLookup.DidNotComplete, lookup);
    }

    private static string ProbeRow()
        => JsonDocument.Parse(ProbeFixtures.Read(FixtureName)).RootElement
            .GetProperty("response")
            .EnumerateArray()
            .Single(row => row.GetProperty("foreignId").GetString() == ProbeForeignId)
            .GetRawText();
}
