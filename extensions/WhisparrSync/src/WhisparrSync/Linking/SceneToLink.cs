namespace WhisparrSync.Linking;

// One scene to hand over. With a file row named, that file alone is linked and imported, in the
// library path it is in.
internal sealed record SceneToLink(int CoveId, string RemoteId, int? FileId);
