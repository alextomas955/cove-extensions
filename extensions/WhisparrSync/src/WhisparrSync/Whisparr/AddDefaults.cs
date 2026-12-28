
namespace WhisparrSync.Whisparr;

/// <summary>What an add needs from Whisparr, read when the action runs.</summary>
internal sealed record AddDefaults(int QualityProfileId, string RootFolderPath);
