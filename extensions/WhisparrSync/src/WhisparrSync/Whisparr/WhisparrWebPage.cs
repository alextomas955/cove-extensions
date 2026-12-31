using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// Pages in Whisparr's own web interface: a scene under /movie, a studio and a performer under their
// own routes, each by its foreign id. A scene page resolves a numeric id as a foreign id before a
// row id, so a row id can open another scene. The interface is under the same URL base as the API,
// so the path of the address is kept.
internal static class WhisparrWebPage
{
    // The web address the user entered, where a browser can open it, and otherwise the address Cove
    // reaches Whisparr on.
    internal static Uri AddressFor(string webAddress, WhisparrBinding binding)
        => WhisparrBinding.TryReadAddress(webAddress, out var web) ? web : binding.BaseAddress;

    internal static string Scene(Uri address, string foreignId)
        => On(address, "movie/" + Uri.EscapeDataString(foreignId));

    // By its title slug, which for some movies is not the foreign id. A foreign id that is a number would be
    // read as a row id.
    internal static string Movie(Uri address, string titleSlug)
        => On(address, "movie/" + Uri.EscapeDataString(titleSlug));

    internal static string Entity(Uri address, WhisparrEntityKind kind, string foreignId)
        => On(
            address,
            kind switch
            {
                WhisparrEntityKind.Studio => "studio/",
                WhisparrEntityKind.Performer => "performer/",
                _ => throw new ArgumentOutOfRangeException(
                    nameof(kind), kind, "Whisparr has no page for an entity of this kind."),
            } + Uri.EscapeDataString(foreignId));

    internal static WhisparrPageLinks LinksOn(Uri address)
        => new(On(address, "activity/queue"), On(address, "wanted/missing"), On(address, "calendar"));

    private static string On(Uri address, string page) => $"{address.AbsoluteUri.TrimEnd('/')}/{page}";
}
