namespace WhisparrSync.Import;

/// <summary>What one ingest did, named by cause.</summary>
/// <remarks>
/// This is the extension's own reading, not the answer the inbound route gives: an anonymous caller
/// is told only whether the event was one this product acts on.
/// </remarks>
public enum ImportOutcome
{
    /// <summary>Exactly one candidate verified and the host registered it.</summary>
    Imported,

    /// <summary>
    /// The library already held a file at the resolved path, so this delivery registered nothing.
    /// </summary>
    /// <remarks>
    /// Not a refusal, and counted as an import by nothing. It is what the second of the two
    /// channels to reach one file reports.
    /// </remarks>
    AlreadyHeld,

    /// <summary>
    /// The delivery named a link this extension handed the instance, so the library already holds
    /// those bytes under the reader's own name and this delivery registered nothing.
    /// </summary>
    /// <remarks>
    /// Not a refusal and not an import. It is what the instance reports back after taking in a file
    /// the linking half gave it a second name for, which is every owned file on every library run.
    /// Registering the reported path would give the reader a second row for one file, named after a
    /// file identity rather than after anything they recognise.
    /// </remarks>
    AlreadyHeldUnderTheReadersOwnName,

    /// <summary>
    /// Cove has no metadata server for the source the delivery names, so nothing was read, imported
    /// or recorded.
    /// </summary>
    /// <remarks>
    /// Not a refusal: nothing is listed. The backstop keeps its place on such a delivery, so it takes
    /// the file in from the instance's history once the server is added.
    /// </remarks>
    HeldForMetadataServer,

    /// <summary>The delivery named an event this product acts on and no path it could read.</summary>
    RefusedUnreadablePayload,

    /// <summary>The reporting instance declares no root folder.</summary>
    RefusedNoReportedRoots,

    /// <summary>The reporting instance could not be asked which roots it declares.</summary>
    /// <remarks>
    /// Says nothing about the file, so the backstop keeps its place and reads the record again.
    /// </remarks>
    RefusedReportedRootsUnread,

    /// <summary>The reported path lies under none of the roots the reporting instance declares.</summary>
    RefusedPathOutsideEveryReportedRoot,

    /// <summary>The host declares no library path to look under.</summary>
    RefusedNoLibraryRoots,

    /// <summary>No candidate was a file on disk, so the product does not know where the file is.</summary>
    RefusedNotFound,

    /// <summary>
    /// More than one candidate was a file on disk, so the product cannot say which one the delivery
    /// meant, and refuses rather than choosing.
    /// </summary>
    RefusedAmbiguous,

    /// <summary>The host's own import could not be reached from this extension's container.</summary>
    RefusedHostImportUnavailable,

    /// <summary>
    /// More than one item in the library carries the identifier the delivery named, so the product
    /// cannot say which scene the delivery meant, and refuses rather than choosing.
    /// </summary>
    RefusedAmbiguousIdentity,

    /// <summary>
    /// The library holds a file row at the resolved path that no item claims, and the delivery named
    /// no identifier to say which item should claim it.
    /// </summary>
    RefusedDetachedFileWithoutIdentity,

    /// <summary>
    /// The library holds the file on one item, and another item carries the identifier the delivery
    /// named.
    /// </summary>
    RefusedHeldByAnotherVideo,

    /// <summary>The host was asked to take a verified file and would not.</summary>
    RefusedHostRefusedFile,

    /// <summary>
    /// The file arrived in the folder this extension keeps for the entity, and no name for it could
    /// be made in the library.
    /// </summary>
    /// <remarks>
    /// The downloaded file is left where it is and nothing is registered. Reported rather than
    /// passed over: a file left there is one no later pass removes, because removal is confined to
    /// names this extension composed, so a persistent refusal is a reader's disk filling with
    /// downloads nothing says are there.
    /// </remarks>
    RefusedArrivalNotPlaced,
}
