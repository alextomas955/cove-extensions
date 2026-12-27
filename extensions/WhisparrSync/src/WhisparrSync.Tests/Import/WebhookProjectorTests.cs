using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The fixture is an input, taken verbatim from a delivery an instance made, and every expected
// value below is transcribed by hand from it: one computed from the document it checks would agree
// with that document whatever it said.
public sealed class WebhookProjectorTests
{
    private const string Capture = "whisparr-v5-5.0.0.320-download-delivery.json";

    private const string DownloadEventType = "Download";

    [Fact]
    public void TheCaptureReadsAsTheFileAndTheSceneItNamed()
    {
        var reading = WebhookProjector.Read(MetadataSource.StashDb, Captured());

        Assert.Equal(WebhookProjectionOutcome.Projected, reading.Outcome);
        Assert.Equal(DownloadEventType, reading.EventType);

        var candidate = Assert.IsType<ImportCandidate>(reading.Candidate);
        Assert.Equal(MetadataSource.StashDb, candidate.Source);
        Assert.Equal(
            "/data/lib2/moved-scene/2013-06-10 - La Pequena Fugitiva.mp4", candidate.ReportedPath);
        Assert.Equal(2000000, candidate.ReportedSize);
        Assert.Equal(
            DateTimeOffset.Parse("2026-12-06T21:53:55.3611789Z", CultureInfo.InvariantCulture),
            candidate.RecordedAt);
        Assert.Equal("ddad979c-1e3f-4df1-9581-5c2c94923ffe", candidate.RemoteId);
    }

    // The movie carries a member per source and no foreign id, so the member read is the one for the
    // source the instance reads. The body holds both so the case fails if either source reads the
    // other's member.
    [Theory]
    [InlineData(MetadataSource.StashDb, "ddad979c-1e3f-4df1-9581-5c2c94923ffe")]
    [InlineData(MetadataSource.ThePornDb, "87316")]
    public void TheIdentifierIsTheMemberOfTheSourceTheInstanceReads(
        MetadataSource source, string expected)
    {
        var body = Captured();
        ((JsonObject)body["movie"]!)["tpdbId"] = 87316;

        Assert.Equal(expected, WebhookProjector.Read(source, body).Candidate?.RemoteId);
    }

    // One lineage carries its identifier as a number whose unset value is zero, so a scene that was
    // never matched still renders one, as a number or as text. The last three are the bound: an
    // identifier is refused for being zero, not for beginning with a zero digit.
    [Theory]
    [InlineData("0", null)]
    [InlineData("\"0\"", null)]
    [InlineData("\"00\"", null)]
    [InlineData("\"01\"", "01")]
    [InlineData("\"0abc\"", "0abc")]
    [InlineData("\"0e2e0e2e\"", "0e2e0e2e")]
    public void AZeroIdentifierNamesNoScene(string stashId, string? expected)
    {
        var body = Captured();
        ((JsonObject)body["movie"]!)["stashId"] = JsonNode.Parse(stashId);

        Assert.Equal(expected, WebhookProjector.Read(MetadataSource.StashDb, body).Candidate?.RemoteId);
    }

    // An instance whose source could not be read still delivers a file to register.
    [Fact]
    public void ADeliveryReadWithNoSourceProjectsWithNoIdentifier()
    {
        var reading = WebhookProjector.Read(null, Captured());

        Assert.Equal(WebhookProjectionOutcome.Projected, reading.Outcome);
        Assert.Null(reading.Candidate!.Source);
        Assert.Null(reading.Candidate.RemoteId);
    }

    // The instance's other item types, spelled as its ItemType enum names them. The capture itself
    // reads "Scene" and projects, above.
    [Theory]
    [InlineData("Movie")]
    [InlineData("Jav")]
    public void ADownloadOfAnItemOtherThanASceneIsIgnored(string itemType)
    {
        var body = Captured();
        ((JsonObject)body["movie"]!)["itemType"] = itemType;

        var reading = WebhookProjector.Read(MetadataSource.StashDb, body);

        Assert.Equal(WebhookProjectionOutcome.Ignored, reading.Outcome);
        Assert.Null(reading.Candidate);
    }

    // Only the import delivery has been captured, so these spellings are not claimed to be the ones an
    // instance sends. What is fixed here is the rule that decides them: an event type this product has
    // not measured is ignored rather than acted on, whatever it is called.
    [Theory]
    [InlineData("Grab")]
    [InlineData("Rename")]
    [InlineData("MovieFileDelete")]
    [InlineData("Test")]
    [InlineData("download")]
    public void AnEventTypeOtherThanTheMeasuredOneIsIgnored(string eventType)
    {
        var body = Captured();
        body["eventType"] = eventType;

        var reading = WebhookProjector.Read(MetadataSource.StashDb, body);

        Assert.Equal(WebhookProjectionOutcome.Ignored, reading.Outcome);
        Assert.Equal(eventType, reading.EventType);
        Assert.Null(reading.Candidate);
    }

    // An event this product handles whose body it did not understand is a different fact from an event
    // it does not handle, and reporting them alike would hide the first.
    [Fact]
    public void AnActListEventWithNoReadablePathIsItsOwnRefusal()
    {
        var body = Captured();
        body.Remove("movieFile");

        var reading = WebhookProjector.Read(MetadataSource.StashDb, body);

        Assert.Equal(WebhookProjectionOutcome.NoReadablePath, reading.Outcome);
        Assert.Equal(DownloadEventType, reading.EventType);
        Assert.Null(reading.Candidate);
    }

    [Fact]
    public void ABodyNamingNoEventTypeIsUnreadable()
    {
        var body = Captured();
        body.Remove("eventType");

        Assert.Equal(
            WebhookProjectionOutcome.Unreadable,
            WebhookProjector.Read(MetadataSource.StashDb, body).Outcome);
        Assert.Equal(
            WebhookProjectionOutcome.Unreadable,
            WebhookProjector.Read(MetadataSource.StashDb, null).Outcome);
    }

    [Fact]
    public void ABlankPathIsNoPath()
    {
        var body = Captured();
        ((JsonObject)body["movieFile"]!)["path"] = "   ";

        Assert.Equal(
            WebhookProjectionOutcome.NoReadablePath,
            WebhookProjector.Read(MetadataSource.StashDb, body).Outcome);
    }

    // A scene the instance has not identified has no shared identifier to carry, and the file is still
    // one to register. Matching is a later step, and the absence is what tells it so.
    [Fact]
    public void ADeliveryCarryingNoRemoteIdentifierStillProjects()
    {
        var body = Captured();
        ((JsonObject)body["movie"]!).Remove("stashId");

        var reading = WebhookProjector.Read(MetadataSource.StashDb, body);

        Assert.Equal(WebhookProjectionOutcome.Projected, reading.Outcome);
        Assert.Null(reading.Candidate!.RemoteId);
    }

    // Freshly parsed each time, so a mutating case cannot affect another.
    private static JsonObject Captured()
        => Assert.IsType<JsonObject>(JsonNode.Parse(ProbeFixtures.Read(Capture)));
}
