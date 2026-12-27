using System.Net.Http.Headers;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// Turns the answer to one status read into the kind that describes it.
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

    public static ConnectionFailureKind Classify(WhisparrAnswer<StatusReading> answered)
    {
        // Runs before the content-type test. The status decides, not the outcome, because an answer that
        // was too large to read still says by its status that the key was rejected.
        var outcome = answered.StatusCode is { } status ? WhisparrAnswer.OutcomeOf(status) : WhisparrOutcome.NoAnswer;
        if (outcome is WhisparrOutcome.NoAnswer or WhisparrOutcome.Failed)
        {
            return ConnectionFailureKind.Unreachable;
        }

        if (outcome is WhisparrOutcome.KeyRejected)
        {
            return ConnectionFailureKind.KeyRejected;
        }

        if (!IsJsonMediaType(answered.Value?.ContentType))
        {
            return ConnectionFailureKind.NotWhisparr;
        }

        // A problem+json body reaches here, parses, and fails on the absent version.
        if (answered.Value?.Document is not { } document || string.IsNullOrWhiteSpace(document.Version))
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
