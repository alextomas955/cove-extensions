namespace WhisparrSync.Import;

/// <summary>What one ingest did, as far as its callers act on it.</summary>
/// <remarks>
/// Why a file was refused is an <see cref="Contracts.ImportRefusalCause"/>, which the refusal is
/// logged and listed under. An anonymous caller is told only whether the event was one this product
/// acts on.
/// </remarks>
internal enum ImportOutcome
{
    /// <summary>The library holds the file: this delivery registered it, or it was there already.</summary>
    InLibrary,

    /// <summary>
    /// Cove has no metadata server for the source the delivery names, so nothing was read, imported
    /// or recorded.
    /// </summary>
    /// <remarks>
    /// Not a refusal: nothing is listed. The backstop keeps its place on such a delivery, so it takes
    /// the file in from the instance's history once the server is added.
    /// </remarks>
    HeldForMetadataServer,

    /// <summary>The reporting instance could not be asked which roots it declares.</summary>
    /// <remarks>
    /// Says nothing about the file, so the backstop keeps its place and reads the record again.
    /// </remarks>
    RootFoldersNotRead,

    /// <summary>The library did not take the file, and the refusal is listed under its cause.</summary>
    Refused,

    /// <summary>The ingest failed before it could say anything about the file.</summary>
    Failed,
}
