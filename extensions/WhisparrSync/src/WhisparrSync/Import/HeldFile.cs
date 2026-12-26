namespace WhisparrSync.Import;

/// <summary>A file row the library holds at one path.</summary>
/// <remarks>
/// A null video key is a row no item claims, the state
/// <see cref="CoveLibraryPort.DetachSupersededFilesAsync"/> leaves behind. Reading it as "the
/// library holds nothing here" would hand the host's own import a path it already has a row for and
/// no item to attach it to, which is the one input that import answers by throwing.
/// </remarks>
internal sealed record HeldFile(int FileId, int? VideoId);
