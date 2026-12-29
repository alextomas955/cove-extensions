using System.Globalization;
using System.Text.RegularExpressions;
using WhisparrSync.Options;

namespace WhisparrSync.Whisparr;

/// <summary>Why Whisparr did not take a request, in words that can go in Cove's log.</summary>
internal static partial class RefusalText
{
    internal const int MaxLength = 300;

    private const string LeftOut = "(left out)";

    /// <summary>
    /// Whisparr's own message in an error answer, on one line and shortened, or null where it gave none.
    /// It names the folder that was sent, a studio, a performer or an address, and those are left out.
    /// </summary>
    internal static string? In(string? body)
        => BoundedText.Shorten(WhisparrPayloadReader.SaidIn(body), MaxLength) is { } said
            ? NameOrPath().Replace(Breaks().Replace(said, " "), LeftOut).Trim()
            : null;

    internal static string Of(WhisparrAnswer? answer)
        => answer switch
        {
            null or { Outcome: WhisparrOutcome.NoAnswer } => "no answer arrived",
            { Outcome: WhisparrOutcome.TooLarge } => "the answer was too large to read",
            { StatusCode: null or (>= 200 and < 300) } => "the answer could not be used",
            { StatusCode: { } status, Refusal: { } said }
                => string.Create(CultureInfo.InvariantCulture, $"answered {status}: {said}"),
            { StatusCode: { } status } => string.Create(CultureInfo.InvariantCulture, $"answered {status}"),
        };

    [GeneratedRegex(@"[\s\p{Cc}]+")]
    private static partial Regex Breaks();

    // Whisparr writes a name between square brackets, and a path between quotes or at the end. A path can
    // hold a quote, so it ends at the first quote that Whisparr's own words follow. The text can be cut
    // inside a name or a path, which then reaches to the last mark or to the end.
    [GeneratedRegex(@"\[(.*\]|.*)|'(?=[a-z]:[\\/]|[\\/])(.*?'(?= (is|does|cannot) )|.*'|.*)|(?<!\w)(\w+://|[a-z]:[\\/]|\\\\|/(?=\S)).*",
        RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex NameOrPath();
}
