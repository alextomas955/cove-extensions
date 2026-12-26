using System.Text.Json.Nodes;
using WhisparrSync.Identity;
using WhisparrSync.Import;

namespace WhisparrSync.Tests.Import;

// The event vocabulary here is the history route's, which spells in camelCase what the webhook
// surface spells in PascalCase. The pin below is the history spelling, and a projector that answered
// to the webhook's would act on nothing an instance's history ever holds.
public sealed class HistoryProjectorTests
{
    private const string ImportedPath = "/whisparr-media/scene.mp4";

    // Transcribed by hand from the history route's own rendering. An expectation computed from the
    // module it checks agrees with that module however wrong both are.
    [Fact]
    public void TheActedEventTypeIsTheHistorySpelling()
        => Assert.Equal("downloadFolderImported", HistoryProjector.ImportedEventType);

    // Whisparr renders every value in a record's data as text. The size is kept apart from the reported
    // one, so the candidate is verified on presence alone. A file an instance never matched is still a
    // file to register, and the absent identifier is what tells a later match there is nothing to match
    // on.
    [Fact]
    public void AnImportRecordProjectsToACandidateAtTheImportedPath()
    {
        var reading = HistoryProjector.Read(MetadataSource.StashDb, Record(ImportedPath));

        Assert.Equal(HistoryProjectionOutcome.Projected, reading.Outcome);
        Assert.Equal(ImportedPath, reading.Candidate?.ReportedPath);
        Assert.Equal(MetadataSource.StashDb, reading.Candidate?.Source);
        Assert.Null(reading.Candidate?.ReportedSize);
        Assert.Equal(2000000, reading.Candidate?.RecordedSize);
        Assert.Equal(new DateTimeOffset(2026, 8, 30, 12, 0, 0, TimeSpan.Zero), reading.Candidate?.RecordedAt);
        Assert.Null(reading.Candidate?.RemoteId);
    }

    // The embedded movie's foreign id is the identifier in whichever source the instance reads.
    [Theory]
    [InlineData("1703a150-ceec-4953-ac10-d7ebc7d0974f")]
    [InlineData("87316")]
    public void ARecordProjectsTheEmbeddedMoviesForeignId(string foreignId)
    {
        var reading = HistoryProjector.Read(
            MetadataSource.StashDb, Embedding(new JsonObject { ["foreignId"] = foreignId }));

        Assert.Equal(HistoryProjectionOutcome.Projected, reading.Outcome);
        Assert.Equal(foreignId, reading.Candidate?.RemoteId);
    }

    // The control for the case above: a reader that fell back to the per-source member would pass it
    // with the foreign-id rule untested.
    [Fact]
    public void AMovieNamingOnlyASourceMemberYieldsNoIdentifier()
        => Assert.Null(
            HistoryProjector.Read(
                MetadataSource.StashDb,
                Embedding(new JsonObject { ["stashId"] = "1703a150-ceec-4953-ac10-d7ebc7d0974f" }))
                .Candidate?.RemoteId);

    // Read as an identifier, an unset rendering would make every unmatched scene the same scene.
    [Fact]
    public void AnUnsetForeignIdYieldsNone()
        => Assert.Null(
            HistoryProjector.Read(MetadataSource.StashDb, Embedding(new JsonObject { ["foreignId"] = "" }))
                .Candidate?.RemoteId);

    [Theory]
    [InlineData("scene", true)]
    [InlineData("movie", false)]
    [InlineData("jav", false)]
    public void OnlyASceneImportProjects(string itemType, bool projects)
    {
        var reading = HistoryProjector.Read(
            MetadataSource.StashDb,
            Embedding(new JsonObject { ["foreignId"] = "87316", ["itemType"] = itemType }));

        Assert.Equal(
            projects ? HistoryProjectionOutcome.Projected : HistoryProjectionOutcome.Ignored,
            reading.Outcome);
    }

    [Theory]
    [InlineData("grabbed")]
    [InlineData("downloadFailed")]
    [InlineData("movieFileDeleted")]
    [InlineData("Download")]
    public void AnEventTypeThisProductDoesNotActOnProjectsToNothing(string eventType)
    {
        var record = Record(ImportedPath);
        record["eventType"] = eventType;

        var reading = HistoryProjector.Read(MetadataSource.StashDb, record);

        Assert.Equal(HistoryProjectionOutcome.Ignored, reading.Outcome);
        Assert.Null(reading.Candidate);
    }

    [Fact]
    public void AnImportRecordCarryingNoPathIsNamed()
    {
        var record = Record(ImportedPath);
        record["data"] = new JsonObject();

        var reading = HistoryProjector.Read(MetadataSource.StashDb, record);

        Assert.Equal(HistoryProjectionOutcome.NoReadablePath, reading.Outcome);
        Assert.Null(reading.Candidate);
    }

    [Fact]
    public void ARecordNamingNoEventTypeIsIgnored()
        => Assert.Equal(
            HistoryProjectionOutcome.Ignored,
            HistoryProjector.Read(MetadataSource.StashDb, new JsonObject()).Outcome);

    [Fact]
    public void AbsentRecordsAreIgnored()
        => Assert.Equal(
            HistoryProjectionOutcome.Ignored,
            HistoryProjector.Read(MetadataSource.StashDb, null).Outcome);

    [Fact]
    public void ThePagedEnvelopesRecordsAreRead()
    {
        var records = HistoryProjector.RecordsIn(
            $$"""{"page":1,"pageSize":50,"totalRecords":2,"records":[{{Record(ImportedPath).ToJsonString()}},{{Record(ImportedPath).ToJsonString()}}]}""");

        Assert.Equal(2, records?.Count);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"records":{}}""")]
    public void AnAnswerThatIsNotAPageReadsAsNoPage(string body)
        => Assert.Null(HistoryProjector.RecordsIn(body));

    // The control for the four above: an answer nobody could read and a page holding nothing mean
    // opposite things to a walk, and one refuses the pass while the other ends it.
    [Fact]
    public void AnEmptyPageIsAPage()
        => Assert.Empty(Assert.IsType<JsonArray>(HistoryProjector.RecordsIn("""{"records":[]}""")));

    [Fact]
    public void EachRecordsInstantIsReadInPageOrder()
    {
        var page = new JsonArray(
            Record(ImportedPath, "2026-08-30T12:00:00Z"),
            Record(ImportedPath, "2026-08-30T11:59:00Z"));

        Assert.Equal(
            [
                new DateTimeOffset(2026, 8, 30, 12, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 8, 30, 11, 59, 0, TimeSpan.Zero),
            ],
            HistoryProjector.InstantsIn(page));
    }

    // The stop rule compares this against a stored instant, so a page read in the host container's zone
    // would place every record by however that container is configured.
    [Fact]
    public void AnInstantCarryingNoZoneIsReadAsUniversal()
        => Assert.Equal(
            new DateTimeOffset(2026, 8, 30, 12, 0, 0, TimeSpan.Zero),
            Assert.IsType<DateTimeOffset>(
                HistoryProjector.InstantsIn(new JsonArray(Record(ImportedPath, "2026-08-30T12:00:00")))?[0]));

    [Fact]
    public void APageCarryingARecordWithNoReadableInstantYieldsNone()
    {
        var undated = Record(ImportedPath);
        undated.Remove("date");

        Assert.Null(HistoryProjector.InstantsIn(new JsonArray(Record(ImportedPath), undated)));
    }

    private static JsonObject Record(string path, string date = "2026-08-30T12:00:00Z")
        => new()
        {
            ["eventType"] = HistoryProjector.ImportedEventType,
            ["date"] = date,
            ["sourceTitle"] = "Cove.E2E.Seeded.0.1080p.WEB-DL",
            ["data"] = new JsonObject { ["importedPath"] = path, ["size"] = "2000000" },
        };

    private static JsonObject Embedding(JsonObject movie)
    {
        var record = Record(ImportedPath);
        record["movie"] = movie;
        return record;
    }
}
