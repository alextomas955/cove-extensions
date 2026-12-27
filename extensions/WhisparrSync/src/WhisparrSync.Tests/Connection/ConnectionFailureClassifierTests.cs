using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

public sealed class ConnectionFailureClassifierTests
{
    private const string JsonContentType = "application/json; charset=utf-8";

    [Fact]
    public void ATransportFailureIsUnreachable()
        => Assert.Equal(
            ConnectionFailureKind.Unreachable,
            ConnectionFailureClassifier.Classify(new WhisparrAnswer<StatusReading>(WhisparrOutcome.NoAnswer, null, null)));

    // Whisparr answers a rejected key with 401 and an empty content-type, so a
    // table that tested content type before status would read this input as not the API.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void UnauthorizedWithNoContentTypeIsARejectedKey(string? contentType)
        => Assert.Equal(
            ConnectionFailureKind.KeyRejected,
            ConnectionFailureClassifier.Classify(
                Answered(401, contentType, document: null)));

    [Fact]
    public void ForbiddenIsARejectedKey()
        => Assert.Equal(
            ConnectionFailureKind.KeyRejected,
            ConnectionFailureClassifier.Classify(
                Answered(403, contentType: null, document: null)));

    // An answer past the read bound has no body, and its status still tells the two apart.
    [Theory]
    [InlineData(401, ConnectionFailureKind.KeyRejected)]
    [InlineData(200, ConnectionFailureKind.NotWhisparr)]
    public void AnAnswerTooLargeToReadIsJudgedOnItsStatus(int status, ConnectionFailureKind expected)
        => Assert.Equal(
            expected,
            ConnectionFailureClassifier.Classify(
                new WhisparrAnswer<StatusReading>(WhisparrOutcome.TooLarge, status, null)));

    // What a proxy in front of Whisparr answers while Whisparr is stopped or starts.
    [Theory]
    [InlineData(502, "text/html")]
    [InlineData(503, null)]
    [InlineData(500, JsonContentType)]
    public void AnAnswerThatWhisparrFailedIsUnreachable(int status, string? contentType)
        => Assert.Equal(
            ConnectionFailureKind.Unreachable,
            ConnectionFailureClassifier.Classify(
                Answered(status, contentType, document: null)));

    // An empty content-type on a non-401 is the measured shape of a 404 under /api/v5.
    [Fact]
    public void ANotFoundWithNoContentTypeIsNotWhisparr()
        => Assert.Equal(
            ConnectionFailureKind.NotWhisparr,
            ConnectionFailureClassifier.Classify(
                Answered(404, "", document: null)));

    [Fact]
    public void JsonThatDidNotParseIsNotWhisparr()
        => Assert.Equal(
            ConnectionFailureKind.NotWhisparr,
            ConnectionFailureClassifier.Classify(
                Answered(
                    200,
                    JsonContentType,
                    WhisparrStatusDocument.Parse("<html><body>not json</body></html>"))));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("[1,2,3]")]
    public void JsonWithNoVersionIsNotWhisparr(string body)
        => Assert.Equal(
            ConnectionFailureKind.NotWhisparr,
            ConnectionFailureClassifier.Classify(
                Answered(200, JsonContentType, WhisparrStatusDocument.Parse(body))));

    // A problem document is valid JSON, so it passes the media type and parse steps and is refused
    // only for the version it does not carry.
    [Fact]
    public void AProblemDocumentIsNotWhisparr()
    {
        var document = WhisparrStatusDocument.Parse(
            """{"type":"about:blank","title":"Not Found","status":404}""");

        Assert.NotNull(document);
        Assert.Null(document.Version);
        Assert.Equal(
            ConnectionFailureKind.NotWhisparr,
            ConnectionFailureClassifier.Classify(
                Answered(404, "application/problem+json; charset=utf-8", document)));
    }

    [Theory]
    [InlineData("Radarr")]
    [InlineData("Sonarr")]
    [InlineData("Lidarr")]
    public void AnotherApplicationIsAVersionNotManaged(string appName)
        => Assert.Equal(
            ConnectionFailureKind.VersionNotManaged,
            ConnectionFailureClassifier.Classify(Answered(Document("5.0.0.1", appName))));

    // Case-insensitive, so the comparison does not turn on a spelling this code never measured.
    [Theory]
    [InlineData("Whisparr")]
    [InlineData("whisparr")]
    [InlineData("WHISPARR")]
    public void WhisparrIsKnownByItsNameInAnyCase(string appName)
        => Assert.Equal(
            ConnectionFailureKind.Connected,
            ConnectionFailureClassifier.Classify(Answered(Document("5.0.0.320", appName))));

    [Theory]
    [InlineData("1.0.0.1")]
    [InlineData("2.2.0.231")]
    [InlineData("3.3.8.1097")]
    [InlineData("4.0.0.1")]
    [InlineData("6.0.0.1")]
    [InlineData("50.0.0.1")]
    [InlineData("not-a-version")]
    public void AnotherMajorIsAVersionNotManaged(string version)
        => Assert.Equal(
            ConnectionFailureKind.VersionNotManaged,
            ConnectionFailureClassifier.Classify(Answered(Document(version, "Whisparr"))));

    // The document a real Whisparr sent.
    [Fact]
    public void WhatWhisparrItselfAnsweredIsConnected()
        => Assert.Equal(
            ConnectionFailureKind.Connected,
            ConnectionFailureClassifier.Classify(Answered(WhisparrStatusDocument.Parse(
                ProbeFixtures.Read("whisparr-v5-5.0.0.320-system-status.json"))!)));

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
    [InlineData("text/html", ConnectionFailureKind.NotWhisparr)]
    [InlineData("text/html; charset=utf-8", ConnectionFailureKind.NotWhisparr)]
    [InlineData("", ConnectionFailureKind.NotWhisparr)]
    [InlineData(null, ConnectionFailureKind.NotWhisparr)]
    [InlineData("not a media type at all", ConnectionFailureKind.NotWhisparr)]
    public void AMediaTypeIsJudgedOnItsMediaTypeAlone(
        string? contentType, ConnectionFailureKind expected)
        => Assert.Equal(
            expected,
            ConnectionFailureClassifier.Classify(
                Answered(
                    200, contentType, Document("5.0.0.320", "Whisparr"))));

    private static WhisparrAnswer<StatusReading> Answered(WhisparrStatusDocument document)
        => Answered(200, JsonContentType, document);

    private static WhisparrAnswer<StatusReading> Answered(
        int status, string? contentType, WhisparrStatusDocument? document)
        => new(WhisparrAnswer.OutcomeOf(status), status, new StatusReading(contentType, document));

    private static WhisparrStatusDocument Document(string version, string appName)
        => new(version, appName);
}
