namespace WhisparrSync.Library;

/// <summary>How many of some videos carry no identifier from one source, out of how many.</summary>
internal sealed record VideosWithoutSourceId(int Count, int Total);
