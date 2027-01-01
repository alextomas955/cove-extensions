using WhisparrSync.Contracts;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

/// <summary>
/// A root folder of Whisparr, and whether one of Cove's library paths holds it. <c>Possible</c> is empty for
/// one that is held. Otherwise it is the library paths that can be the folder, those that the user can enter
/// a path for first.
/// </summary>
internal sealed record RootFolderMatch(
    OfferedRootFolder RootFolder, bool IsHeld, IReadOnlyList<FolderAddressRefusal> Possible)
{
    /// <summary>
    /// Whether the folder can only be a library path that has no video yet. A first download to it is what
    /// shows that it is.
    /// </summary>
    internal bool AwaitsAFirstVideo
        => Possible.Count > 0
            && Possible.All(refusal => refusal.Refusal is FolderAgreementRefusal.NoFileToProbeWith);

    internal static IReadOnlyList<RootFolderMatch> Of(
        IReadOnlyList<OfferedRootFolder> rootFolders, IReadOnlyList<AddressedFolder> libraryPaths)
    {
        var refused = libraryPaths
            .Where(read => read.Refusal is not null)
            .Select(read => new FolderAddressRefusal(read.CoveRoot, read.Refusal!.Value, read.Tried))
            .ToList();
        return
        [
            .. rootFolders.Select(rootFolder =>
            {
                var isHeld = libraryPaths.Any(read => read.InstancePath is { } spelled
                    && PathText.IsAtOrBelow(rootFolder.Path, spelled));
                return new RootFolderMatch(rootFolder, isHeld, isHeld ? [] : PossibleFor(rootFolder.Path, refused));
            }),
        ];
    }

    /// <summary>
    /// Where a scene with no file can be added. Cove finds a download only in a folder that it holds, so
    /// another one is offered only while there is none.
    /// </summary>
    internal static IReadOnlyList<OfferedRootFolder> ForAdds(IReadOnlyList<RootFolderMatch> matches)
    {
        List<OfferedRootFolder> held = [.. matches.Where(match => match.IsHeld).Select(match => match.RootFolder)];
        return held.Count > 0
            ? held
            : [.. matches.Where(match => match.AwaitsAFirstVideo).Select(match => match.RootFolder)];
    }

    // A library path that Whisparr was asked about under this folder can be it, and so can one that there was
    // nothing to ask about. That both programs spell it alike is no proof: two containers often have
    // different folders at one path.
    private static IReadOnlyList<FolderAddressRefusal> PossibleFor(
        string rootFolder, IReadOnlyList<FolderAddressRefusal> refused)
        => [.. refused
            .Where(refusal => refusal.Tried.Count == 0
                || refusal.Tried.Any(tried => PathText.IsAtOrBelow(tried, rootFolder)))
            .OrderBy(refusal => refusal.Refusal is FolderAgreementRefusal.NoFileToProbeWith)
            .ThenBy(refusal => refusal.Refusal is FolderAgreementRefusal.NoFileOnDisk)];
}
