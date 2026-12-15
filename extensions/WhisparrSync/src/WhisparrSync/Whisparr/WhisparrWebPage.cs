using System.Globalization;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// Addresses of pages in the instance's own web interface, on the routes that interface links to
// itself: a scene under /movie by the instance's row id, which its page reads as well as a slug, and
// a studio or a performer by its foreign id. Whisparr serves the interface under the same URL base
// as its API, so the path of the address is kept.
internal static class WhisparrWebPage
{
    // The web address a person stated, where it is one a browser can be sent to, and otherwise the
    // address Cove reaches the instance on.
    internal static Uri AddressFor(string webAddress, WhisparrBinding binding)
        => WhisparrBinding.TryReadAddress(webAddress, out var web) ? web : binding.BaseAddress;

    internal static string Scene(Uri address, int instanceSceneId)
        => On(address, "movie", instanceSceneId.ToString(CultureInfo.InvariantCulture));

    internal static string Entity(Uri address, WhisparrEntityKind kind, string foreignId)
        => On(
            address,
            kind switch
            {
                WhisparrEntityKind.Studio => "studio",
                WhisparrEntityKind.Performer => "performer",
                _ => throw new ArgumentOutOfRangeException(
                    nameof(kind), kind, "Whisparr has no page for an entity of this kind."),
            },
            foreignId);

    private static string On(Uri address, string route, string id)
        => $"{address.AbsoluteUri.TrimEnd('/')}/{route}/{Uri.EscapeDataString(id)}";
}
