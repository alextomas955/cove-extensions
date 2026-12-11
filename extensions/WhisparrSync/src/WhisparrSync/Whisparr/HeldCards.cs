namespace WhisparrSync.Whisparr;

/// <summary>What an instance holds for one card.</summary>
/// <remarks>A null member is one the answering row carried no value for.</remarks>
public sealed record WhisparrHeldCard(bool? Monitored, bool? HasFile);
