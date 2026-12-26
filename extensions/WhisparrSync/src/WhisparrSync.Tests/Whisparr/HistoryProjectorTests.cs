using System.Text.Json.Nodes;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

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

    // Whisparr renders every value in a record's data as text. A file an instance never matched is still a
    // file to register, and the absent identifier is what tells a later match there is nothing to match
    // on.
    [Fact]
    public void AnImportRecordNamesTheImportedPathAndItsSize()
        => Assert.Equal(new HistoryImport(ImportedPath, null, 2000000), ImportOf(Record(ImportedPath)));

    // The embedded movie's foreign id is the identifier in whichever source the instance reads.
    [Theory]
    [InlineData("1703a150-ceec-4953-ac10-d7ebc7d0974f")]
    [InlineData("87316")]
    public void ARecordProjectsTheEmbeddedMoviesForeignId(string foreignId)
        => Assert.Equal(
            foreignId, ImportOf(Embedding(new JsonObject { ["foreignId"] = foreignId }))?.RemoteId);

    // The control for the case above: a reader that fell back to the per-source member would pass it
    // with the foreign-id rule untested.
    [Fact]
    public void AMovieNamingOnlyASourceMemberYieldsNoIdentifier()
        => Assert.Null(
            Assert.IsType<HistoryImport>(
                ImportOf(Embedding(new JsonObject { ["stashId"] = "1703a150-ceec-4953-ac10-d7ebc7d0974f" })))
                .RemoteId);

    // Read as an identifier, an unset rendering would make every unmatched scene the same scene.
    [Fact]
    public void AnUnsetForeignIdYieldsNone()
        => Assert.Null(
            Assert.IsType<HistoryImport>(ImportOf(Embedding(new JsonObject { ["foreignId"] = "" }))).RemoteId);

    [Theory]
    [InlineData("scene", true)]
    [InlineData("movie", false)]
    [InlineData("jav", false)]
    public void OnlyASceneImportProjects(string itemType, bool projects)
        => Assert.Equal(
            projects,
            ImportOf(Embedding(new JsonObject { ["foreignId"] = "87316", ["itemType"] = itemType })) is not null);

    [Theory]
    [InlineData("grabbed")]
    [InlineData("downloadFailed")]
    [InlineData("movieFileDeleted")]
    [InlineData("Download")]
    public void AnEventTypeThisProductDoesNotActOnProjectsToNothing(string eventType)
    {
        var record = Record(ImportedPath);
        record["eventType"] = eventType;

        Assert.Null(ImportOf(record));
    }

    [Fact]
    public void AnImportRecordCarryingNoPathIsNamed()
    {
        var record = Record(ImportedPath);
        record["data"] = new JsonObject();

        Assert.Null(Assert.IsType<HistoryImport>(ImportOf(record)).Path);
    }

    [Fact]
    public void ARecordNamingNoEventTypeIsIgnored()
    {
        var record = Record(ImportedPath);
        record.Remove("eventType");

        Assert.Null(ImportOf(record));
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"records":{}}""")]
    public void AnAnswerThatIsNotAPageReadsAsNoPage(string body)
        => Assert.Null(HistoryProjector.PageIn(body));

    // The control for the four above: an answer nobody could read and a page holding nothing mean
    // opposite things to a walk, and one refuses the pass while the other ends it.
    [Fact]
    public void AnEmptyPageIsAPage()
        => Assert.Empty(Assert.IsType<HistoryPage>(PageOf()).Records);

    [Fact]
    public void EachRecordsInstantIsReadInPageOrder()
        => Assert.Equal(
            [
                new DateTimeOffset(2026, 8, 30, 12, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 8, 30, 11, 59, 0, TimeSpan.Zero),
            ],
            PageOf(Record(ImportedPath, "2026-08-30T12:00:00Z"), Record(ImportedPath, "2026-08-30T11:59:00Z"))
                ?.Records.Select(record => record.At));

    // The stop rule compares this against a stored instant, so a page read in the host container's zone
    // would place every record by however that container is configured.
    [Fact]
    public void AnInstantCarryingNoZoneIsReadAsUniversal()
        => Assert.Equal(
            new DateTimeOffset(2026, 8, 30, 12, 0, 0, TimeSpan.Zero),
            PageOf(Record(ImportedPath, "2026-08-30T12:00:00"))?.Records[0].At);

    [Fact]
    public void APageCarryingARecordWithNoReadableInstantYieldsNone()
    {
        var undated = Record(ImportedPath);
        undated.Remove("date");

        Assert.Null(PageOf(Record(ImportedPath), undated));
    }

    // One record without an id leaves a page that ids cannot place.
    [Fact]
    public void TheIdsOfAPageAreReadOnlyWhereEachRecordCarriesOne()
    {
        var numbered = Record(ImportedPath);
        numbered["id"] = 7;

        Assert.Equal([7], PageOf((JsonObject)numbered.DeepClone())?.Ids);
        Assert.Null(PageOf(numbered, Record(ImportedPath))?.Ids);
    }

    private static HistoryPage? PageOf(params JsonNode[] records)
        => HistoryProjector.PageIn(new JsonObject { ["records"] = new JsonArray(records) }.ToJsonString());

    private static HistoryImport? ImportOf(JsonObject record)
        => Assert.IsType<HistoryPage>(PageOf(record)).Records[0].Import;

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
