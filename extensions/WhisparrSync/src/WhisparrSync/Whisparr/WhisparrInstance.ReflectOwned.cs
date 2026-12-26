using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The reads a linking run takes before it acts, and the submit that attaches what it composed.
internal sealed partial class WhisparrInstance
{
    /// <summary>Reads the instance's whole media management resource.</summary>
    /// <remarks>
    /// The setup check takes two settings from it. Attaching an owned file transfers no file data
    /// while the hard-link setting is on, and with it off every import mode duplicates the data. With
    /// the automatic folder rename on, the instance moves the attached files itself. Nothing is
    /// attached while either is wrong.
    /// </remarks>
    public Task<WhisparrResponse> ReadMediaManagementAsync(CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMediaManagementConfigApi>().GetConfigMediamanagementAsync(ct));

    /// <summary>Reads the instance's whole naming resource.</summary>
    /// <remarks>
    /// These config routes replace what they are sent, so a write that does not carry the whole
    /// answer back resets every member it leaves out.
    /// </remarks>
    public Task<WhisparrResponse> ReadNamingSettingsAsync(CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.INamingConfigApi>().GetConfigNamingAsync(ct));

    /// <summary>What the instance reads out of the file at <paramref name="path"/>.</summary>
    /// <remarks>
    /// The quality and the languages an import must carry come from here rather than from anything
    /// composed locally. The instance opens the file and reads its picture size, so a file whose
    /// name states no quality is read by what it holds, as on the instance's own imports.
    /// <para>
    /// One file per call. The instance opens each file it is asked about and reads it, and a request
    /// covering several costs the sum of them, so one slow file would carry the rest of the request
    /// past the budget and lose their readings with it.
    /// </para>
    /// </remarks>
    // The parameter is named for a folder and takes one file's path too. The same route's POST looks
    // like a reading of one file and takes the quality off the name alone, which records a file
    // whose name states none as the lowest one. Naming the scene here would make the instance ignore
    // the path and answer with the scene's whole folder.
    //
    // Sent under the library budget: the instance opens the file and reads it, which on a large one
    // runs past the ordinary budget.
    public Task<WhisparrResponse> ReadFileAsync(string path, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return GeneratedReadAsync(
            api => api.Api<WhisparrApi.IManualImportApi>().GetManualimportAsync(
                folder: path, filterExistingFiles: false, cancellationToken: ct),
            WhisparrTransport.LibraryReadTimeout);
    }

    /// <summary>Every file the instance records under its scene <paramref name="entityId"/>.</summary>
    /// <remarks>
    /// The scene's own row names one file. An instance that imported a second file beside one still
    /// on disk records both, and the scene's row goes on naming the first.
    /// </remarks>
    public Task<WhisparrResponse> ReadRecordedFilesAsync(int entityId, CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMovieFileApi>().GetMoviefileAsync(
                movieId: new List<int> { entityId }, cancellationToken: ct));

    /// <summary>Attaches the files <paramref name="files"/> describes to what the instance holds.</summary>
    /// <remarks>
    /// Each row names the instance's own entry by id. Its quality and languages are what
    /// <see cref="ReadFileAsync"/> answered for that file, never composed: the instance refuses a row
    /// missing either. Sent once, like every acting request.
    /// </remarks>
    public Task<WhisparrResponse> AttachOwnedFilesAsync(JsonNode files, CancellationToken ct)
        => GeneratedCommandAsync(WhisparrBodyProjector.AttachFiles(files), ct);

    /// <summary>What the instance reports at <paramref name="directory"/>, files included.</summary>
    /// <remarks>
    /// A path the instance cannot open answers an empty listing rather than a failure, so the
    /// question has a definitive yes or no. <paramref name="directory"/> reaches the instance as a
    /// query value, as the directory itself whether or not its spelling carries a trailing
    /// separator, and can never change which route is issued.
    /// <para>
    /// An answer's row count grows with the directory, so a caller reads one directory at a time and
    /// reduces each answer rather than accumulating it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is blank.</exception>
    public Task<WhisparrResponse> ReadInstanceFolderAsync(string directory, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var asDirectory = WhisparrTransport.WithTrailingSeparator(directory);

        return GeneratedReadAsync(
            api => api.Api<WhisparrApi.IFileSystemApi>().GetFilesystemAsync(
                path: asDirectory,
                includeFiles: true,
                allowFoldersWithoutTrailingSlashes: true,
                cancellationToken: ct));
    }
}
