using WhisparrSync.Contracts;

namespace WhisparrSync.Missing;

// The scene a mark addresses: the entity whose catalogue listed it, and the provider's identifier
// for the scene itself.
internal sealed record OwnedSceneAddress(
    WhisparrEntityKind Owning, int CoveId, string ProviderSceneId);
