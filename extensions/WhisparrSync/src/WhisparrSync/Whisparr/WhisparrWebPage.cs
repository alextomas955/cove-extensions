using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// Addresses of pages in the instance's own web interface, on the routes that interface links to
// itself: a scene under /movie, a studio and a performer under their own routes, each by its foreign
// id. A scene page resolves a numeric id as a foreign id before a row id, so a row id can open
// another scene. Whisparr serves the interface under the same URL base as its API, so the path of the
// address is kept.
internal static class WhisparrWebPage
{
    // The web address a person stated, where it is one a browser can be sent to, and otherwise the
    // address Cove reaches the instance on.
    internal static Uri AddressFor(string webAddress, WhisparrBinding binding)
        => WhisparrBinding.TryReadAddress(webAddress, out var web) ? web : binding.BaseAddress;

    internal static string Scene(Uri address, string foreignId)
        => On(address, "movie", foreignId);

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
