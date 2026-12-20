namespace WhisparrSync.Contracts;

/// <summary>What the signed-in account may do with Whisparr Sync, as the routes it would call decide it.</summary>
/// <remarks>
/// <c>CanChangeWhisparr</c> is whether the account holds the permission every route that changes
/// Whisparr requires, so a control can state that it is unavailable before a press is refused.
/// <c>CanOpenSettings</c> is whether Cove shows the account this extension's settings tab, which it
/// does only for an account that may change Cove's own settings.
/// </remarks>
public sealed record AccessView(bool CanChangeWhisparr, bool CanOpenSettings);
