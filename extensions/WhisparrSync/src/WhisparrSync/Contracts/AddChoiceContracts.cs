namespace WhisparrSync.Contracts;

/// <summary>What an add can name in the connected Whisparr.</summary>
/// <remarks>
/// <c>Address</c> is the Whisparr the lists belong to, and null where none is connected. A save of a
/// choice sends it back, so a choice made from one Whisparr's lists is never stored for another.
/// <para>
/// A null list was not read, which is not the same as an instance holding none. Each list is in the
/// order Whisparr answered it.
/// </para>
/// <para>
/// <c>DefaultQualityProfileId</c> and <c>DefaultRootFolder</c> are what an add names where the
/// settings store no choice. Each is null where its list offers nothing an add can name.
/// </para>
/// </remarks>
public sealed record AddChoicesView(
    string? Address,
    IReadOnlyList<QualityProfileChoice>? QualityProfiles,
    int? DefaultQualityProfileId,
    IReadOnlyList<RootFolderChoice>? RootFolders,
    string? DefaultRootFolder);

/// <summary>One quality profile in Whisparr.</summary>
public sealed record QualityProfileChoice(int Id, string Name);

/// <summary>One root folder in Whisparr.</summary>
/// <remarks>
/// <c>Accessible</c> is false only where Whisparr said that it cannot reach the folder.
/// <c>FreeSpace</c> is in bytes, and null where Whisparr gave none.
/// </remarks>
public sealed record RootFolderChoice(string Path, bool Accessible, long? FreeSpace);
