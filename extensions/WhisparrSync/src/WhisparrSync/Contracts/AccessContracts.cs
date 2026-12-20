namespace WhisparrSync.Contracts;

/// <summary>What the signed-in account may do with Whisparr Sync, as the routes it would call decide it.</summary>
/// <remarks>
/// <c>CanChangeWhisparr</c> is whether the account holds the permission every route that changes
/// Whisparr requires, so a control can state that it is unavailable before a press is refused.
/// </remarks>
public sealed record AccessView(bool CanChangeWhisparr);
