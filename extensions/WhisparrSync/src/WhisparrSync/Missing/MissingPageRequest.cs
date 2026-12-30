using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

// Page is counted from one. Fresh reads Whisparr's catalogue again rather than the held copy.
internal sealed record MissingPageRequest(
    WhisparrEntityKind Kind,
    int CoveId,
    int Page,
    int PerPage,
    string? Sort,
    string? TitleSearch,
    IReadOnlyDictionary<string, string> Filters,
    bool Fresh = false);

// Source is the metadata source Whisparr identifies scenes by. PageAddress is where the Open in
// Whisparr links are built.
internal sealed record MissingPageContext(
    MetadataSource Source,
    ResolvedProvider? Provider,
    WhisparrInstance Instance,
    Uri PageAddress)
{
    // Null beside the refusal where no connection is configured, or where Whisparr did not say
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
            { SourceRead.Outcome: WhisparrOutcome.VersionTooOld } => (null, MissingRefusalKind.WhisparrTooOld),
            _ => (null, MissingRefusalKind.WhisparrCatalogueNotRead),
        };
}
