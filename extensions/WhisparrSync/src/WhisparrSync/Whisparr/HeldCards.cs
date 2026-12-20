namespace WhisparrSync.Whisparr;

/// <summary>What an instance holds for one card.</summary>
/// <remarks>
/// A null member is one the answering row carried no value for. <c>InstanceId</c> is the instance's
/// own id for the entry and <c>Path</c> is the folder it records the entry at.
/// </remarks>
public sealed record WhisparrHeldCard(
    bool? Monitored, bool? HasFile, int? InstanceId = null, string? Path = null);
