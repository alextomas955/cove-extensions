namespace WhisparrSync.Contracts;

/// <summary>
/// <c>QueueCount</c> is the number on Whisparr's own queue badge, which counts downloads it cannot
/// match and pending releases too. Null is a queue that was not read, not an empty one.
/// </summary>
public sealed record WhisparrActivityView(int? QueueCount, DateTimeOffset? LastImportAtUtc);
