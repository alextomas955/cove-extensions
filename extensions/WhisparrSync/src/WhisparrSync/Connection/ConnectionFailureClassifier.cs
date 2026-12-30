using System.Net.Http.Headers;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Turns the answer to one status read into the kind that describes it.</summary>
/// <remarks>
/// The order matters. A rejected key answers with an empty content type, and a proxy whose Whisparr
/// is down answers with a web page, so the status is tested before the content type. A wrong
/// address can answer 200 with a web page, so a success status alone proves nothing.
/// </remarks>
internal static class ConnectionFailureClassifier
{
    private const string WhisparrAppName = "Whisparr";

    // An older build does not find a scene by its foreignId alone. Some refuse the lookup, and some
    // answer with every scene they hold.
    internal static readonly Version OldestSupported = new(5, 0, 0, 582);

    internal static bool IsTooOld(string? version)
        => Version.TryParse(version, out var read) && read < OldestSupported;

    public static ConnectionFailureKind Classify(WhisparrAnswer<StatusReading> answered)
    {
        // Before the content-type test. The status decides, because an answer that was too large to
        // read still says by its status that the key was rejected.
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

        // A problem+json body parses, and has no version.
        if (answered.Value?.Document is not { } document || string.IsNullOrWhiteSpace(document.Version))
        {
            return ConnectionFailureKind.NotWhisparr;
        }

        if (OtherApplication(document) is not null)
        {
            return ConnectionFailureKind.VersionNotManaged;
        }

        if (!Version.TryParse(document.Version, out var version) || version.Major != OldestSupported.Major)
        {
            return ConnectionFailureKind.VersionNotManaged;
        }

        return IsTooOld(document.Version) ? ConnectionFailureKind.VersionTooOld : ConnectionFailureKind.Connected;
    }

    // Null for Whisparr and for a document whose name is absent or empty.
    internal static string? OtherApplication(WhisparrStatusDocument? document)
        => document?.AppName is { Length: > 0 } appName
            && !appName.Equals(WhisparrAppName, StringComparison.OrdinalIgnoreCase)
                ? appName
                : null;

    // Compared on the media type alone, because Whisparr's values carry a charset parameter. A
    // +json suffix counts.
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
