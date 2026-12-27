namespace WhisparrSync.Whisparr;

/// <summary>One performer an instance names on a catalogue scene.</summary>
internal sealed record WhisparrCataloguePerformer(string ForeignId, string Name);

/// <summary>One scene of an entity's catalogue, as the connected instance holds it.</summary>
/// <remarks>
/// InstanceSceneId is the id the instance addresses its own row by, which is not the number the
/// metadata source issued. Null where the instance holds no entry for the scene.
/// </remarks>
internal sealed record WhisparrCatalogueScene(
    string ProviderSceneId,
    string Title,
    string? ReleaseDate,
    string? CoverUrl,
    string? StudioName,
    string? Description,
    IReadOnlyList<WhisparrCataloguePerformer> Performers,
    IReadOnlyList<string> Tags,
    bool Monitored,
    int? InstanceSceneId);
