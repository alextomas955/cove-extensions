namespace WhisparrSync.Api;

/// <summary>The one catalogue scene a route names, under the entity whose tab listed it.</summary>
/// <remarks>Every member binds by name from the route. The identifier is the provider's, not the
/// instance's.</remarks>
internal sealed record MissingSceneRoute(string Kind, int CoveId, string ProviderSceneId);
