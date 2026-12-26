using WhisparrSync.Monitoring;

namespace WhisparrSync.Missing;

// What the add behind the catalogue tab reaches past the connection itself. Bundled the way
// BackgroundWork is, so the route lambda names one parameter for them all.
internal sealed record MissingEntryAccess(
    EntityIdentityPort Identities, InstanceCatalogueCache Cache, BackgroundWork Work,
    MissingIdentityResolver Resolver);
