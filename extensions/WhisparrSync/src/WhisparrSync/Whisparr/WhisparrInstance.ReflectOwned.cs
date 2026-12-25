using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The reads a linking run takes before it acts, and the submit that attaches what it composed.
internal sealed partial class WhisparrInstance
{
    public Task<WhisparrResponse> ReadHardlinkSettingAsync(CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IMediaManagementConfigApi>().GetConfigMediamanagementAsync(ct));

    public Task<WhisparrResponse> ReadNamingSettingsAsync(CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.INamingConfigApi>().GetConfigNamingAsync(ct));

    // The instance's own reading of the file itself. Sent under the library budget: it opens the
    // file and reads it, which on a large one runs past the ordinary budget.
    public Task<WhisparrResponse> ReadFileAsync(OwnedFilePlacement file, CancellationToken ct)
        => GeneratedReadAsync(
            api => api.Api<WhisparrApi.IManualImportApi>().PostManualimportAsync(
                WhisparrBodyProjector.ReadOwnedFile(file), ct),
            WhisparrTransport.LibraryReadTimeout);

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
