using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>A scene and Whisparr's own row for it.</summary>
internal sealed record SceneGround(SceneVerbTarget Resolved, SceneOnInstance Row);

/// <summary>A scene and what Whisparr's exclusion list says of it.</summary>
internal sealed record SceneExclusionGround(SceneVerbTarget Resolved, SceneExclusionLookup Held);
