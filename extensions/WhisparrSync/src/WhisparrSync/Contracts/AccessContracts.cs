namespace WhisparrSync.Contracts;

/// <summary>
/// <c>CanChangeWhisparr</c> is the permission that every route that changes Whisparr requires.
/// <c>CanOpenSettings</c> is whether Cove shows the account this extension's settings tab.
/// </summary>
public sealed record AccessView(bool CanChangeWhisparr, bool CanOpenSettings);
