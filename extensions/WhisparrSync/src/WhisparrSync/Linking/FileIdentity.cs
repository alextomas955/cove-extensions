namespace WhisparrSync.Linking;

/// <summary>What the host's filesystem calls one file: the volume it is on and its number there.</summary>
/// <remarks>
/// Neither half identifies a file alone, because a file number is unique only within its volume.
/// The pair survives a rename and a move within the volume, and a copy of a file carries a
/// different pair, so it is what two systems holding the same bytes under different names pair on.
/// </remarks>
internal readonly record struct FileIdentity(ulong Volume, ulong Number);
