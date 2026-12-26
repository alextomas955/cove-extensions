namespace WhisparrSync.Library;

/// <summary>One identifier the library holds, and the folder it is registered from.</summary>
/// <remarks>
/// A null <c>Folder</c> means the library holds no file for that identifier, so it is registered
/// and no folder is linked for it.
/// </remarks>
internal sealed record LibrarySceneInFolder(string? Folder, string RemoteId);
