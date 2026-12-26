namespace WhisparrSync.Import;

/// <summary>The record a metadata source supplied could not be written to the library.</summary>
/// <remarks>
/// Raised apart from a source that applied nothing, because a caller that cannot tell the two apart
/// can only report the source, which in this case answered.
/// </remarks>
internal sealed class EnrichmentNotCommittedException(Exception inner)
    : Exception("The record the metadata source supplied could not be committed.", inner);
