namespace WhisparrSync.Contracts;

/// <summary>
/// <c>QueueCount</c> is the number on Whisparr's own queue badge, which counts downloads it cannot
/// match and pending releases too. Null is a queue that was not read, not an empty one.
/// <c>Pages</c> is null without a connection.
/// </summary>
public sealed record WhisparrActivityView(
    int? QueueCount, DateTimeOffset? LastImportAtUtc, WhisparrPageLinks? Pages);

/// <summary>The addresses of three pages in Whisparr's own web interface.</summary>
public sealed record WhisparrPageLinks(string Queue, string Wanted, string Calendar);
