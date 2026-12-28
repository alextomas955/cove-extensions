using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The fixture is a delivery a real Whisparr made. Every expected value is copied from it by hand,
// because a computed one would agree with it whatever it said.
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

    // The body holds the member of each source, so the case fails if either source reads the
    // other's.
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

    // An unset identifier can arrive as zero, as a number or as text. The last three only begin
    // with a zero digit.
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

    // Whisparr's other item types, spelled as its ItemType enum names them.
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

    [Fact]
    public void ABlankPathIsNoPath()
    {
        var body = Captured();
        ((JsonObject)body["movieFile"]!)["path"] = "   ";

        Assert.Equal(
            WebhookProjectionOutcome.NoReadablePath,
            WebhookProjector.Read(MetadataSource.StashDb, body).Outcome);
    }

    private static JsonObject Captured()
        => Assert.IsType<JsonObject>(JsonNode.Parse(ProbeFixtures.Read(Capture)));
}
