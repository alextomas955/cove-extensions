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

    // Whisparr answers a rejected key with 401 and an empty content-type, so the status has to be
    // read before the content type.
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

    // Whisparr answers a 404 under /api/v5 with an empty content-type.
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

    // A problem document is valid JSON, so only the missing version refuses it.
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

    [Theory]
    [InlineData("Whisparr")]
    [InlineData("whisparr")]
    [InlineData("WHISPARR")]
    public void WhisparrIsKnownByItsNameInAnyCase(string appName)
        => Assert.Equal(
            ConnectionFailureKind.Connected,
            ConnectionFailureClassifier.Classify(Answered(Document(WhisparrDouble.SupportedVersion, appName))));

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

    [Theory]
    [InlineData("5.0.0.320")]
    [InlineData(WhisparrDouble.TooOldVersion)]
    [InlineData("5.0")]
    public void AnEarlierBuildOfTheSameMajorIsTooOld(string version)
        => Assert.Equal(
            ConnectionFailureKind.VersionTooOld,
            ConnectionFailureClassifier.Classify(Answered(Document(version, "Whisparr"))));

    [Theory]
    [InlineData(WhisparrDouble.SupportedVersion)]
    [InlineData("5.0.0.1000")]
    [InlineData("5.1.0.1")]
    public void TheOldestSupportedBuildAndEveryLaterOneAreConnected(string version)
        => Assert.Equal(
            ConnectionFailureKind.Connected,
            ConnectionFailureClassifier.Classify(Answered(Document(version, "Whisparr"))));

    // The document a real Whisparr sent, which is one from before the oldest supported build.
    [Fact]
    public void WhatWhisparrItselfAnsweredIsReadAsWhisparr()
        => Assert.Equal(
            ConnectionFailureKind.VersionTooOld,
            ConnectionFailureClassifier.Classify(Answered(WhisparrStatusDocument.Parse(
                ProbeFixtures.Read("whisparr-v5-5.0.0.320-system-status.json"))!)));

    // A form with no space after the semicolon is one that a comparison with the raw header would
    // miss. A wrong address answers 200 text/html, so a status test cannot refuse it.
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
                    200, contentType, Document(WhisparrDouble.SupportedVersion, "Whisparr"))));

    private static WhisparrAnswer<StatusReading> Answered(WhisparrStatusDocument document)
        => Answered(200, JsonContentType, document);

    private static WhisparrAnswer<StatusReading> Answered(
        int status, string? contentType, WhisparrStatusDocument? document)
        => new(WhisparrAnswer.OutcomeOf(status), status, new StatusReading(contentType, document));

    private static WhisparrStatusDocument Document(string version, string appName)
        => new(version, appName);
}
