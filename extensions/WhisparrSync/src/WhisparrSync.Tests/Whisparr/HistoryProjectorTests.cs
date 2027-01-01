using System.Text.Json.Nodes;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The history spells in camelCase what the webhook spells in PascalCase.
public sealed class HistoryProjectorTests
{
    private const string ImportedPath = "/whisparr-media/scene.mp4";

    // Copied by hand, because an expectation computed from the module would agree with it.
    [Fact]
    public void TheActedEventTypeIsTheHistorySpelling()
        => Assert.Equal("downloadFolderImported", HistoryProjector.ImportedEventType);

    // Whisparr renders every value in a record's data as text. A file it never matched is still a
    // file to import, with no identifier.
    [Fact]
    public void AnImportRecordNamesTheImportedPathAndItsSize()
        => Assert.Equal(new HistoryImport(ImportedPath, null, 2000000, HeldId: 5), ImportOf(Record(ImportedPath)));

    // Whisparr writes the last one where it found a file on disk, such as one that came back from its recycle bin.
    [Theory]
    [InlineData("movieFileDeleted", false)]
    [InlineData("diskScanImported", true)]
    public void AnImportCountsUnlessTheNewestRecordOfThePageSaysThatItsFileWasDeleted(string newest, bool counts)
    {
        var found = Record(ImportedPath);
        found["id"] = 9;
        found["eventType"] = "diskScanImported";
        var gone = new JsonObject
        {
            ["id"] = 8,
            ["date"] = "2026-09-04T10:00:00Z",
            ["eventType"] = "movieFileDeleted",
            ["sourceTitle"] = ImportedPath,
            ["data"] = new JsonObject { ["reason"] = "Manual" },
        };
        JsonObject[] page = [gone, Record(ImportedPath)];
        if (newest == "diskScanImported")
        {
            page = [found, .. page];
        }

        var body = new JsonObject { ["records"] = new JsonArray([.. page]) }.ToJsonString();

        Assert.Equal(counts, HistoryProjector.PageIn(body)![^1].Import is not null);
    }

    // The embedded movie's foreign id is the identifier in whichever source Whisparr reads.
    [Theory]
    [InlineData("1703a150-ceec-4953-ac10-d7ebc7d0974f")]
    [InlineData("87316")]
    public void ARecordProjectsTheEmbeddedMoviesForeignId(string foreignId)
        => Assert.Equal(
            foreignId, ImportOf(Embedding(new JsonObject { ["foreignId"] = foreignId }))?.RemoteId);

    // The member of a source is not a substitute for the foreign id.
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
    [InlineData("scene", true, "87316", null)]
    [InlineData("movie", true, null, "87316")]
    [InlineData("jav", false, null, null)]
    public void AMovieIsReadApartFromASceneAndAnyOtherItemIsLeftOut(
        string itemType, bool projects, string? sceneId, string? movieId)
    {
        var import = ImportOf(Embedding(new JsonObject { ["foreignId"] = "87316", ["itemType"] = itemType }));

        Assert.Equal(
            (projects, sceneId, movieId), (import is not null, import?.RemoteId, import?.Movie?.ForeignId));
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

    // An answer nobody could read refuses the pass, and a page holding nothing ends it.
    [Fact]
    public void AnEmptyPageIsAPage()
        => Assert.Empty(PageOf()!);

    [Fact]
    public void EachRecordsInstantIsReadInPageOrder()
        => Assert.Equal(
            [
                new DateTimeOffset(2026, 8, 30, 12, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 8, 30, 11, 59, 0, TimeSpan.Zero),
            ],
            PageOf(Record(ImportedPath, "2026-08-30T12:00:00Z"), Record(ImportedPath, "2026-08-30T11:59:00Z"))
                ?.Select(record => record.At));

    // The walk compares this with a stored instant, so the time zone of the machine must not move
    // it.
    [Fact]
    public void AnInstantCarryingNoZoneIsReadAsUniversal()
        => Assert.Equal(
            new DateTimeOffset(2026, 8, 30, 12, 0, 0, TimeSpan.Zero),
            PageOf(Record(ImportedPath, "2026-08-30T12:00:00"))?[0].At);

    [Theory]
    [InlineData("date")]
    [InlineData("id")]
    public void APageCarryingARecordWithNoReadableInstantOrIdYieldsNone(string left)
    {
        var unplaced = Record(ImportedPath);
        unplaced.Remove(left);

        Assert.Null(PageOf(Record(ImportedPath), unplaced));
    }

    private static IReadOnlyList<HistoryRecord>? PageOf(params JsonNode[] records)
        => HistoryProjector.PageIn(new JsonObject { ["records"] = new JsonArray(records) }.ToJsonString());

    private static HistoryImport? ImportOf(JsonObject record)
        => PageOf(record)![0].Import;

    private static JsonObject Record(string path, string date = "2026-08-30T12:00:00Z")
        => new()
        {
            ["id"] = 7,
            ["movieId"] = 5,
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
