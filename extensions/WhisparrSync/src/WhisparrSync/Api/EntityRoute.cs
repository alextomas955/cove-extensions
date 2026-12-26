namespace WhisparrSync.Api;

/// <summary>The Cove entity a route segment names.</summary>
/// <remarks>
/// Both members bind by name from the route. <c>Kind</c> is the caller's spelling and is parsed by
/// the handler, so a segment naming no kind this product expresses is answered rather than thrown
/// on.
/// </remarks>
internal sealed record EntityRoute(string Kind, int CoveId);
