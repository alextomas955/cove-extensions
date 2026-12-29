namespace WhisparrSync.Contracts;

/// <summary>
/// <c>CanChangeWhisparr</c> is the permission of the controls on Cove's ordinary pages.
/// <c>CanConfigure</c> is the permission that a change to the settings requires.
/// <c>CanOpenSettings</c> is whether Cove shows the account this extension's settings tab.
/// </summary>
public sealed record AccessView(bool CanChangeWhisparr, bool CanConfigure, bool CanOpenSettings);
