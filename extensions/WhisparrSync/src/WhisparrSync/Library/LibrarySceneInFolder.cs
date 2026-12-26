namespace WhisparrSync.Library;

/// <summary>One library folder, and one identifier registered from it.</summary>
/// <remarks>
/// A null <c>RemoteId</c> means the folder holds files but no identifier was placed under it, so
/// there is nothing to register here and the folder is still linked.
/// <para>
/// A null <c>Folder</c> means the library holds no file for that identifier, so it is registered
/// and no folder is linked for it. Both are never null at once.
/// </para>
/// </remarks>
internal sealed record LibrarySceneInFolder(string? Folder, string? RemoteId);
