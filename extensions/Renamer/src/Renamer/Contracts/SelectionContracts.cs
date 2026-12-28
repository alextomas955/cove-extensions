namespace Renamer.Contracts;

/// <summary><c>EntityType</c> is Cove's name for the kind, singular or plural and in any case.</summary>
public sealed record RenamerRequest(string EntityType, int[] EntityIds);

public sealed record JobEnqueued(string JobId);
