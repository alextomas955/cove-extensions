namespace WhisparrSync.Api;

/// <summary>
/// <c>Kind</c> is text and is parsed by the handler, so that a segment naming no known kind gets an
/// answer instead of an exception.
/// </summary>
internal sealed record EntityRoute(string Kind, int CoveId);
