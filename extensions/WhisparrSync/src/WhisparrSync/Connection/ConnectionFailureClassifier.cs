using System.Net.Http.Headers;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Everything one connection attempt produced, in the form the classifier reads.</summary>
/// <remarks>
/// Build one through the factories rather than the constructor, so a caller cannot assemble a
/// combination the decision table has no row for.
/// <para>
/// <c>ContentType</c> is the header as received, unparsed. The measured values include a form with
/// no space after the semicolon, so matching the header string would fail on a body that is JSON.
/// </para>
/// </remarks>
internal sealed record ConnectionObservation(
    bool NoResponse,
    int? StatusCode,
    string? ContentType,
    WhisparrStatusDocument? Document)
{
    /// <summary>A request was made and produced no response.</summary>
    public static ConnectionObservation TransportFailed()
        => new(true, null, null, null);

    /// <summary>A request was made and something answered it.</summary>
    public static ConnectionObservation Answered(
        int? statusCode,
        string? contentType,
        WhisparrStatusDocument? document)
        => new(false, statusCode, contentType, document);
}

/// <summary>
/// Turns one connection observation into the kind that describes it.
/// </summary>
/// <remarks>
/// The step order below is load-bearing. A rejected key answers with an empty content-type, and a
/// proxy whose Whisparr is down answers with a web page, so the status test runs before the
/// content-type test. A wrong address answers 200 as a web page, so no step branches on a success
/// status alone.
/// </remarks>
internal static class ConnectionFailureClassifier
{
    // The value appName carries on Whisparr.
    private const string WhisparrAppName = "Whisparr";

    public static ConnectionFailureKind Classify(ConnectionObservation observation)
    {
        if (observation.NoResponse)
        {
            return ConnectionFailureKind.Unreachable;
        }

        // Runs before the content-type test.
        var outcome = observation.StatusCode is { } status ? WhisparrAnswer.OutcomeOf(status) : (WhisparrOutcome?)null;
        if (outcome is WhisparrOutcome.Failed)
        {
            return ConnectionFailureKind.Unreachable;
        }

        if (outcome is WhisparrOutcome.KeyRejected)
        {
            return ConnectionFailureKind.KeyRejected;
        }

        if (!IsJsonMediaType(observation.ContentType))
        {
            return ConnectionFailureKind.NotWhisparr;
        }

        // A problem+json body reaches here, parses, and fails on the absent version.
        if (observation.Document is not { } document || string.IsNullOrWhiteSpace(document.Version))
        {
            return ConnectionFailureKind.NotWhisparr;
        }

        // A negative test, so it cannot mis-refuse a real Whisparr, whose appName is measured.
        if (OtherApplication(document) is not null)
        {
            return ConnectionFailureKind.VersionNotManaged;
        }

        // The version's major decides, and nothing else the document says.
        return document.Version.StartsWith("5.", StringComparison.Ordinal)
            ? ConnectionFailureKind.Connected
            : ConnectionFailureKind.VersionNotManaged;
    }

    // The name of the application that answered in Whisparr's place. Null for Whisparr and for a
    // document whose name is absent or empty.
    internal static string? OtherApplication(WhisparrStatusDocument? document)
        => document?.AppName is { Length: > 0 } appName
            && !appName.Equals(WhisparrAppName, StringComparison.OrdinalIgnoreCase)
                ? appName
                : null;

    // Parsed and compared on the media type alone: the measured values carry a charset parameter,
    // with and without a space after the semicolon. A +json suffix counts.
    private static bool IsJsonMediaType(string? contentType)
    {
        if (!MediaTypeHeaderValue.TryParse(contentType, out var parsed) || parsed.MediaType is not { } mediaType)
        {
            return false;
        }

        return mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
    }
}
