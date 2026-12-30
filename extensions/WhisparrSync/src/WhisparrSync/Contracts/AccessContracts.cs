namespace WhisparrSync.Contracts;

/// <summary>
/// <c>CanChangeWhisparr</c> is the permission of the controls on Cove's ordinary pages.
/// <c>CanConfigure</c> is the permission that a change to the settings requires.
/// <c>CanOpenSettings</c> is whether Cove shows the account this extension's settings tab.
/// <c>CanEditVideos</c> is the permission of Cove's own routes that settle a link that is in question.
/// </summary>
public sealed record AccessView(
    bool CanChangeWhisparr, bool CanConfigure, bool CanOpenSettings, bool CanEditVideos);
