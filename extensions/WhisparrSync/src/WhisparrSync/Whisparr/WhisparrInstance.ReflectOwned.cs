using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The reads a linking run takes before it acts, and the submit that attaches what it composed.
internal sealed partial class WhisparrInstance
{
    public Task<WhisparrResponse> ReadMediaManagementAsync(CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMediaManagementConfigApi>().GetConfigMediamanagementAsync(ct));

    public Task<WhisparrResponse> ReadNamingSettingsAsync(CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.INamingConfigApi>().GetConfigNamingAsync(ct));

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

    public Task<WhisparrResponse> ReadRecordedFilesAsync(int entityId, CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMovieFileApi>().GetMoviefileAsync(
                movieId: new List<int> { entityId }, cancellationToken: ct));

    public Task<WhisparrResponse> AttachOwnedFilesAsync(JsonNode files, CancellationToken ct)
        => GeneratedCommandAsync(WhisparrBodyProjector.AttachFiles(files), ct);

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
