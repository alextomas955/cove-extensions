namespace WhisparrSync.Library;

/// <summary>One library folder, and one identifier registered from it.</summary>
/// <remarks>
/// A null <c>RemoteId</c> is the row of the folder itself, which every folder that holds files has.
/// There is nothing to register for it, and the folder is linked also where no identifier is under it.
/// <para>
/// A null <c>Folder</c> means the library holds no file for that identifier, so it is registered
/// and no folder is linked for it. Both are never null at once.
/// </para>
/// </remarks>
internal sealed record LibrarySceneInFolder(string? Folder, string? RemoteId);
