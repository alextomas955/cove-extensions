namespace WhisparrSync.Whisparr;

/// <summary>One performer an instance names on a catalogue scene.</summary>
internal sealed record WhisparrCataloguePerformer(string ForeignId, string Name);

/// <summary>One scene of an entity's catalogue, as the connected instance holds it.</summary>
/// <remarks>
/// Every scene here is one the instance already has an entry for, so both flags are facts it stated
/// rather than an absence read as false.
/// <para>
/// InstanceSceneId is the id the instance addresses its own row by, which is not the number the
/// metadata source issued. Null where the answer carried none.
/// </para>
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
    bool HasFile,
    int? InstanceSceneId);
