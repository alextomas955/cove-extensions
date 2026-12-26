using Cove.Plugins;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;

namespace WhisparrSync.Missing;

// What adding a studio or performer reaches past the connection itself. Bundled, so the route lambda
// names one parameter for them all.
internal sealed record MissingEntryAccess(
    EntityIdentityPort Identities,
    EntityJobs Jobs,
    IExtensionServiceScopeFactory Scopes,
    InstanceCatalogueCache Cache,
    MissingIdentityResolver Resolver);
