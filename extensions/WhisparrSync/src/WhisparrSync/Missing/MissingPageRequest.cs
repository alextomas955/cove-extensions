using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

// Page is counted from one. Sort, TitleSearch and the filter keys and values are opaque strings the
// provider itself issued. MenusAlreadyHeld skips the facet menu read, which costs one provider call
// per menu and answers the same between pages. Fresh reads the instance's catalogue again rather
// than the copy held from an earlier page.
internal sealed record MissingPageRequest(
    WhisparrEntityKind Kind,
    int CoveId,
    int Page,
    int PerPage,
    string? Sort,
    string? TitleSearch,
    IReadOnlyDictionary<string, string> Filters,
    bool MenusAlreadyHeld,
    bool Fresh = false);

// Source is the metadata source the instance identifies scenes by, read once for the operation.
// PageAddress is where the Open in Whisparr links are built.
internal sealed record MissingPageContext(
    MetadataSource Source,
    ResolvedProvider? Provider,
    WhisparrInstance Instance,
    Uri PageAddress)
{
    // Null beside the refusal where no connection is configured, or where the instance did not say
    // which metadata source it reads: without the source no identifier can be resolved.
    internal static (MissingPageContext? Context, MissingRefusalKind Refusal) Of(
        WhisparrTarget? target, ProviderEndpointPort endpoints)
        => target switch
        {
            null => (null, MissingRefusalKind.NoInstanceConnected),
            { Source: { } source } => (
                new MissingPageContext(
                    source, endpoints.Resolve(source), target.Instance, target.PageAddress),
                MissingRefusalKind.None),
            _ => (null, MissingRefusalKind.WhisparrCatalogueNotRead),
        };
}
