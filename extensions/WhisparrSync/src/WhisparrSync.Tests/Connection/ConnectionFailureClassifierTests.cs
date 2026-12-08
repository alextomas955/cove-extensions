using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

public sealed class ConnectionFailureClassifierTests
{
    private const string JsonContentType = "application/json; charset=utf-8";

    [Fact]
    public void Step1_ATransportFailure_IsUnreachable()
        => Assert.Equal(
            ConnectionFailureKind.Unreachable,
            ConnectionFailureClassifier.Classify(ConnectionObservation.TransportFailed()));

    // Whisparr answers a rejected key with 401 and an empty content-type, so a
    // table that tested content type before status would read this input as not the API.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Step2_UnauthorizedWithNoContentType_IsKeyRejected_NotAWebPage(string? contentType)
        => Assert.Equal(
            ConnectionFailureKind.KeyRejected,
            ConnectionFailureClassifier.Classify(
                ConnectionObservation.Answered(401, contentType, document: null)));

    [Fact]
    public void Step2_Forbidden_FoldsIntoKeyRejected()
        => Assert.Equal(
            ConnectionFailureKind.KeyRejected,
            ConnectionFailureClassifier.Classify(
                ConnectionObservation.Answered(403, contentType: null, document: null)));

    // An empty content-type on a non-401 is the measured shape of a 404 under /api/v5.
    [Fact]
    public void Step3_ANotFoundWithNoContentType_IsNotTheWhisparrApi()
        => Assert.Equal(
            ConnectionFailureKind.NotTheWhisparrApi,
            ConnectionFailureClassifier.Classify(
                ConnectionObservation.Answered(404, "", document: null)));

    [Fact]
    public void Step4_JsonThatDidNotParse_IsNotTheWhisparrApi()
        => Assert.Equal(
            ConnectionFailureKind.NotTheWhisparrApi,
            ConnectionFailureClassifier.Classify(
                ConnectionObservation.Answered(
                    200,
                    JsonContentType,
                    WhisparrStatusDocument.Parse("<html><body>not json</body></html>"))));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[1,2,3]")]
    public void Step4_JsonCarryingNoVersion_IsNotTheWhisparrApi(string body)
        => Assert.Equal(
            ConnectionFailureKind.NotTheWhisparrApi,
            ConnectionFailureClassifier.Classify(
                ConnectionObservation.Answered(200, JsonContentType, WhisparrStatusDocument.Parse(body))));

    // A problem document is valid JSON, so it passes the media type and parse steps and is refused
    // only for the version it does not carry.
    [Fact]
    public void Step4_AProblemDocument_ParsesAndThenFailsOnTheAbsentVersion()
    {
        var document = WhisparrStatusDocument.Parse(
            """{"type":"about:blank","title":"Not Found","status":404}""");

        Assert.NotNull(document);
        Assert.Null(document.Version);
        Assert.Equal(
            ConnectionFailureKind.NotTheWhisparrApi,
            ConnectionFailureClassifier.Classify(
                ConnectionObservation.Answered(404, "application/problem+json; charset=utf-8", document)));
    }

    [Theory]
    [InlineData("Radarr")]
    [InlineData("Sonarr")]
    [InlineData("Lidarr")]
    public void Step5_AnotherApplication_IsVersionNotManaged(string appName)
        => Assert.Equal(
            ConnectionFailureKind.VersionNotManaged,
            ConnectionFailureClassifier.Classify(Answered(Document("5.0.0.1", "master", appName))));

    // Case-insensitive, so the comparison does not turn on a spelling this code never measured.
    [Theory]
    [InlineData("Whisparr")]
    [InlineData("whisparr")]
    [InlineData("WHISPARR")]
    public void Step5_ThisProductsOwnName_PassesThrough(string appName)
        => Assert.Equal(
            ConnectionFailureKind.Connected,
            ConnectionFailureClassifier.Classify(Answered(Document("5.0.0.320", "develop", appName))));

    [Theory]
    [InlineData("1.0.0.1")]
    [InlineData("2.2.0.231")]
    [InlineData("3.3.8.1097")]
    [InlineData("4.0.0.1")]
    [InlineData("6.0.0.1")]
    [InlineData("not-a-version")]
    public void Step6_AMajorThisProductDoesNotManage_IsVersionNotManaged(string version)
        => Assert.Equal(
            ConnectionFailureKind.VersionNotManaged,
            ConnectionFailureClassifier.Classify(Answered(Document(version, "develop", "Whisparr"))));

    // The classifier reads the version major and nothing else, so a branch is not a reason to refuse.
    [Theory]
    [InlineData("5.0.0.320", "develop")]
    [InlineData("5.0.0.320", "main")]
    public void Step7_AManagedMajor_IsConnected(string version, string branch)
        => Assert.Equal(
            ConnectionFailureKind.Connected,
            ConnectionFailureClassifier.Classify(Answered(Document(version, branch, "Whisparr"))));

    // The measured content types, including the form with no space after the semicolon, which a
    // comparison against the raw header string would miss. A wrong address, and an unknown path at
    // the site root, both answer 200 text/html, so a status test cannot refuse them.
    [Theory]
    [InlineData("application/json", ConnectionFailureKind.Connected)]
    [InlineData("application/json; charset=utf-8", ConnectionFailureKind.Connected)]
    [InlineData("application/json;charset=utf-8", ConnectionFailureKind.Connected)]
    [InlineData("APPLICATION/JSON", ConnectionFailureKind.Connected)]
    [InlineData("application/problem+json; charset=utf-8", ConnectionFailureKind.Connected)]
    [InlineData("text/json", ConnectionFailureKind.Connected)]
    [InlineData("text/html", ConnectionFailureKind.NotTheWhisparrApi)]
    [InlineData("text/html; charset=utf-8", ConnectionFailureKind.NotTheWhisparrApi)]
    [InlineData("", ConnectionFailureKind.NotTheWhisparrApi)]
    [InlineData(null, ConnectionFailureKind.NotTheWhisparrApi)]
    [InlineData("not a media type at all", ConnectionFailureKind.NotTheWhisparrApi)]
    public void AMediaTypeIsJudgedOnItsMediaTypeAlone(
        string? contentType, ConnectionFailureKind expected)
        => Assert.Equal(
            expected,
            ConnectionFailureClassifier.Classify(
                ConnectionObservation.Answered(
                    200, contentType, Document("5.0.0.320", "develop", "Whisparr"))));

    private static ConnectionObservation Answered(WhisparrStatusDocument document)
        => ConnectionObservation.Answered(200, JsonContentType, document);

    private static WhisparrStatusDocument Document(string version, string branch, string appName)
        => new(version, branch, appName);
}
