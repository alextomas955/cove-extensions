namespace WhisparrSync.Library;

/// <summary>One file in a library folder, named, and the identifier its video carries.</summary>
internal sealed record LibraryFileIdentity(string FileName, string RemoteId);
