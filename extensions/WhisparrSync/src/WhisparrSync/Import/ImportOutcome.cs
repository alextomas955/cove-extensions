namespace WhisparrSync.Import;

internal enum ImportOutcome
{
    /// <summary>This delivery registered the file, or it was there already.</summary>
    InLibrary,

    /// <summary>
    /// Cove has no metadata server for the source the delivery names. Nothing is listed. The
    /// backstop keeps its place, so it takes the file in once the server is added.
    /// </summary>
    HeldForMetadataServer,

    /// <summary>
    /// Says nothing about the file, so the backstop keeps its place and reads the record again.
    /// </summary>
    RootFoldersNotRead,

    /// <summary>The refusal is listed under its cause.</summary>
    Refused,

    /// <summary>The ingest failed before it could say anything about the file.</summary>
    Failed,
}
