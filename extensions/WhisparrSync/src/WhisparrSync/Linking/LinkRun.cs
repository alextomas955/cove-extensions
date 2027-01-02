using WhisparrSync.Addressing;
using WhisparrSync.Jobs;

namespace WhisparrSync.Linking;

// Counts, and lists that name library paths alone, so no member grows with the library.
internal sealed record LinkRun
{
    internal RunEnding Ending { get; init; }

    // Scenes whose entry Whisparr did not name, or gave no answer about.
    internal int ScenesNotConfirmed { get; init; }

    // Scenes that Whisparr refused to add, or to move to the folder that holds the file.
    internal int ScenesRefused { get; init; }

    internal int ScenesAdded { get; init; }

    // Scenes on Whisparr's exclusion list, which a run that adds scenes leaves out.
    internal int ScenesLeftExcluded { get; init; }

    // Scenes for which Whisparr uses another folder now.
    internal int ScenesMoved { get; init; }

    // One line for each library path whose folders have no known path in Whisparr.
    internal IReadOnlyList<FolderAddressRefusal> AddressRefusals { get; init; } = [];

    // Which root folder a file is in cannot be told without them, so nothing was handed over and every other
    // count is zero.
    internal bool RootsCouldNotBeRead { get; init; }

    // Files whose import Whisparr accepted. It can still fail. A file Whisparr already recorded is counted
    // too, though the run did not send it.
    internal int FilesAttached { get; init; }

    // The part of them that Whisparr already recorded.
    internal int FilesRecorded { get; init; }

    internal int FilesGiven => FilesAttached - FilesRecorded;

    // Scenes with an ID that Whisparr has no entry for.
    internal int ScenesWithoutAnEntry { get; init; }

    // Scenes whose files were deleted, and that no video in Cove has any more.
    internal int ScenesUnmonitored { get; init; }

    internal int ScenesExcluded { get; init; }

    // The ones Whisparr did not take the change for.
    internal int ScenesNotChanged { get; init; }

    // Scenes that a video had before its ID changed, and that Whisparr has or had its file for.
    internal int OldScenes { get; init; }

    internal int OldScenesUnmonitored { get; init; }

    // The ones Whisparr can still have the file for.
    internal int OldScenesLeft { get; init; }

    // Scenes unmonitored because Whisparr had the file, and cannot use it where it is now.
    internal int ScenesOutOfReach { get; init; }

    // The same for movies.
    internal int MoviesNotConfirmed { get; init; }

    internal int MoviesOutOfReach { get; init; }

    internal int MoviesUnmonitored { get; init; }

    internal int MoviesExcluded { get; init; }

    internal int MoviesNotChanged { get; init; }

    internal int NotChanged => ScenesNotChanged + MoviesNotChanged;

    // Files whose import Whisparr did not accept.
    internal int FilesRefused { get; init; }

    // There were files, and none belongs to a scene with an ID from Whisparr's metadata source.
    internal bool NoIdentifiedScene { get; init; }

    internal int PerformersListed { get; init; }

    internal bool PerformersNotAllListed { get; init; }

    // Files Whisparr stated no quality for, or gave no answer about. They are not imported.
    internal int FilesNotRead { get; init; }

    internal int FilesNotOnDisk { get; init; }

    // Whisparr takes no scene whose folder is a root folder itself.
    internal int FilesInARootFolder { get; init; }

    // Files that Whisparr can still have for a scene that their video had before.
    internal int FilesOfOldScenes { get; init; }

    // Library paths, as Whisparr spells them, that no root folder reaches.
    internal IReadOnlyList<string> LibraryPathsWithNoRootFolder { get; init; } = [];

    // For a run that goes on to link the files of the scenes, so that no file is counted twice.
    internal LinkRun OfOldScenes => new()
    {
        ScenesMoved = ScenesMoved,
        OldScenes = OldScenes,
        OldScenesUnmonitored = OldScenesUnmonitored,
        OldScenesLeft = OldScenesLeft,
        ScenesOutOfReach = ScenesOutOfReach,
    };

    internal static LinkRun RootsUnread { get; } = new() { RootsCouldNotBeRead = true };

    // A file whose scene has no usable ID, or no entry in Whisparr, is not one of these: there was
    // nothing to link it to.
    internal bool LeftFilesUnlinked
        => RootsCouldNotBeRead
            || ScenesNotConfirmed > 0
            || ScenesRefused > 0
            || MoviesNotConfirmed > 0
            || AddressRefusals.Count > 0
            || LibraryPathsWithNoRootFolder.Count > 0
            || FilesRefused > 0
            || FilesNotRead > 0
            || FilesNotOnDisk > 0
            || FilesInARootFolder > 0
            || FilesOfOldScenes > 0;

    // A part that stopped makes the whole a stopped run.
    internal LinkRun Plus(LinkRun other)
        => new()
        {
            Ending = other.Ending is RunEnding.Reached ? Ending : other.Ending,
            ScenesNotConfirmed = ScenesNotConfirmed + other.ScenesNotConfirmed,
            ScenesRefused = ScenesRefused + other.ScenesRefused,
            ScenesAdded = ScenesAdded + other.ScenesAdded,
            ScenesLeftExcluded = ScenesLeftExcluded + other.ScenesLeftExcluded,
            ScenesMoved = ScenesMoved + other.ScenesMoved,
            AddressRefusals =
                [.. AddressRefusals.Concat(other.AddressRefusals).DistinctBy(refusal => refusal.CoveRoot)],
            RootsCouldNotBeRead = RootsCouldNotBeRead || other.RootsCouldNotBeRead,
            FilesAttached = FilesAttached + other.FilesAttached,
            FilesRecorded = FilesRecorded + other.FilesRecorded,
            ScenesWithoutAnEntry = ScenesWithoutAnEntry + other.ScenesWithoutAnEntry,
            ScenesUnmonitored = ScenesUnmonitored + other.ScenesUnmonitored,
            ScenesExcluded = ScenesExcluded + other.ScenesExcluded,
            ScenesNotChanged = ScenesNotChanged + other.ScenesNotChanged,
            OldScenes = OldScenes + other.OldScenes,
            OldScenesUnmonitored = OldScenesUnmonitored + other.OldScenesUnmonitored,
            OldScenesLeft = OldScenesLeft + other.OldScenesLeft,
            ScenesOutOfReach = ScenesOutOfReach + other.ScenesOutOfReach,
            MoviesNotConfirmed = MoviesNotConfirmed + other.MoviesNotConfirmed,
            MoviesOutOfReach = MoviesOutOfReach + other.MoviesOutOfReach,
            MoviesUnmonitored = MoviesUnmonitored + other.MoviesUnmonitored,
            MoviesExcluded = MoviesExcluded + other.MoviesExcluded,
            MoviesNotChanged = MoviesNotChanged + other.MoviesNotChanged,
            FilesRefused = FilesRefused + other.FilesRefused,
            NoIdentifiedScene = NoIdentifiedScene || other.NoIdentifiedScene,
            PerformersListed = PerformersListed + other.PerformersListed,
            PerformersNotAllListed = PerformersNotAllListed || other.PerformersNotAllListed,
            FilesNotRead = FilesNotRead + other.FilesNotRead,
            FilesNotOnDisk = FilesNotOnDisk + other.FilesNotOnDisk,
            FilesInARootFolder = FilesInARootFolder + other.FilesInARootFolder,
            FilesOfOldScenes = FilesOfOldScenes + other.FilesOfOldScenes,
            LibraryPathsWithNoRootFolder =
                [.. LibraryPathsWithNoRootFolder.Union(other.LibraryPathsWithNoRootFolder)],
        };
}

/// <summary>
/// Written as each part ends, so a run that is stopped still reports what it did.
/// </summary>
internal sealed class LinkTally
{
    internal LinkRun Total { get; private set; } = new();

    internal void Add(LinkRun part) => Total = Total.Plus(part);
}
