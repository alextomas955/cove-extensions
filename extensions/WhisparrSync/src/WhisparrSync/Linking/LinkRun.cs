using WhisparrSync.Addressing;
using WhisparrSync.Jobs;

namespace WhisparrSync.Linking;

// Counts, and lists that name library paths alone, so no member grows with the library.
internal sealed record LinkRun
{
    internal RunEnding Ending { get; init; }

    // Scenes whose entry Whisparr did not name, or gave no answer about.
    internal int ScenesNotConfirmed { get; init; }

    // Scenes whose entry Whisparr refused to move to the folder that holds the links.
    internal int ScenesRefused { get; init; }

    // One line for each library path whose folders have no known path in Whisparr.
    internal IReadOnlyList<FolderAddressRefusal> AddressRefusals { get; init; } = [];

    // An import made without comparing Whisparr's root folders can copy a file in full, so nothing
    // was handed over and every other count is zero.
    internal bool RootsCouldNotBeRead { get; init; }

    // Files whose import Whisparr accepted. It can still fail. A file Whisparr already recorded is counted
    // too, though the run did not send it.
    internal int FilesAttached { get; init; }

    // Scenes with an ID that Whisparr has no entry for.
    internal int ScenesWithoutAnEntry { get; init; }

    // Names in the folders for links that Cove did not put there. They are left alone.
    internal int NamesNotComposedHere { get; init; }

    // Links whose file left the library, or is linked under another library path now.
    internal int LinksRemoved { get; init; }

    // Links whose file changed too recently or could not be read, that the file system did not let go, or
    // that Whisparr can still need for a scene whose video Cove has.
    internal int LinksWaiting { get; init; }

    // Scenes whose files were deleted, and that no video in Cove has any more.
    internal int ScenesUnmonitored { get; init; }

    internal int ScenesExcluded { get; init; }

    // The ones Whisparr did not take the change for. Their links are kept.
    internal int ScenesNotChanged { get; init; }

    // Scenes that a video had before its ID changed, and that Whisparr has or had its file for.
    internal int OldScenes { get; init; }

    internal int OldScenesUnmonitored { get; init; }

    // The ones Whisparr can still have the file for.
    internal int OldScenesLeft { get; init; }

    // The same three for movies. A movie has no link.
    internal int MoviesUnmonitored { get; init; }

    internal int MoviesExcluded { get; init; }

    internal int MoviesNotChanged { get; init; }

    internal int NotChanged => ScenesNotChanged + MoviesNotChanged;

    internal int FoldersCreated { get; init; }

    internal int LinksMade { get; init; }

    internal int LinksAlreadyThere { get; init; }

    // Files on another drive than the folder for links. Nothing is copied for one.
    internal int LinksOnAnotherDevice { get; init; }

    // Files the file system made no link to, and files whose identity could not be read.
    internal int LinksRefused { get; init; }

    // Files whose import Whisparr did not accept.
    internal int FilesRefused { get; init; }

    // Library paths Cove can make no folder in.
    internal IReadOnlyList<string> RootsWithNoTree { get; init; } = [];

    // There were files, and none belongs to a scene with an ID from Whisparr's metadata source.
    internal bool NoIdentifiedScene { get; init; }

    internal int PerformersListed { get; init; }

    internal bool PerformersNotAllListed { get; init; }

    // Files Whisparr stated no quality for, or gave no answer about. An import needs a quality.
    internal int FilesNotRead { get; init; }

    // Library paths, as Whisparr spells them, that no root folder reaches.
    internal IReadOnlyList<string> LibraryPathsWithNoRootFolder { get; init; } = [];

    internal static LinkRun RootsUnread { get; } = new() { RootsCouldNotBeRead = true };

    // A file whose scene has no usable ID, or no entry in Whisparr, is not one of these: there was
    // nothing to link it to.
    internal bool LeftFilesUnlinked
        => RootsCouldNotBeRead
            || ScenesNotConfirmed > 0
            || ScenesRefused > 0
            || AddressRefusals.Count > 0
            || RootsWithNoTree.Count > 0
            || LibraryPathsWithNoRootFolder.Count > 0
            || LinksOnAnotherDevice > 0
            || LinksRefused > 0
            || FilesRefused > 0
            || FilesNotRead > 0;

    internal int Linked => LinksMade + LinksAlreadyThere;

    // What a library sync adds to its own counts, because its walk gave out the files.
    internal LinkRun OfOldScenes
        => new()
        {
            Ending = Ending,
            LinksRemoved = LinksRemoved,
            LinksWaiting = LinksWaiting,
            OldScenes = OldScenes,
            OldScenesUnmonitored = OldScenesUnmonitored,
            OldScenesLeft = OldScenesLeft,
        };

    // A part that stopped makes the whole a stopped run.
    internal LinkRun Plus(LinkRun other)
        => new()
        {
            Ending = other.Ending is RunEnding.Reached ? Ending : other.Ending,
            ScenesNotConfirmed = ScenesNotConfirmed + other.ScenesNotConfirmed,
            ScenesRefused = ScenesRefused + other.ScenesRefused,
            AddressRefusals =
                [.. AddressRefusals.Concat(other.AddressRefusals).DistinctBy(refusal => refusal.CoveRoot)],
            RootsCouldNotBeRead = RootsCouldNotBeRead || other.RootsCouldNotBeRead,
            FilesAttached = FilesAttached + other.FilesAttached,
            ScenesWithoutAnEntry = ScenesWithoutAnEntry + other.ScenesWithoutAnEntry,
            NamesNotComposedHere = NamesNotComposedHere + other.NamesNotComposedHere,
            LinksRemoved = LinksRemoved + other.LinksRemoved,
            LinksWaiting = LinksWaiting + other.LinksWaiting,
            ScenesUnmonitored = ScenesUnmonitored + other.ScenesUnmonitored,
            ScenesExcluded = ScenesExcluded + other.ScenesExcluded,
            ScenesNotChanged = ScenesNotChanged + other.ScenesNotChanged,
            OldScenes = OldScenes + other.OldScenes,
            OldScenesUnmonitored = OldScenesUnmonitored + other.OldScenesUnmonitored,
            OldScenesLeft = OldScenesLeft + other.OldScenesLeft,
            MoviesUnmonitored = MoviesUnmonitored + other.MoviesUnmonitored,
            MoviesExcluded = MoviesExcluded + other.MoviesExcluded,
            MoviesNotChanged = MoviesNotChanged + other.MoviesNotChanged,
            FoldersCreated = FoldersCreated + other.FoldersCreated,
            LinksMade = LinksMade + other.LinksMade,
            LinksAlreadyThere = LinksAlreadyThere + other.LinksAlreadyThere,
            LinksOnAnotherDevice = LinksOnAnotherDevice + other.LinksOnAnotherDevice,
            LinksRefused = LinksRefused + other.LinksRefused,
            FilesRefused = FilesRefused + other.FilesRefused,
            RootsWithNoTree = [.. RootsWithNoTree.Union(other.RootsWithNoTree)],
            NoIdentifiedScene = NoIdentifiedScene || other.NoIdentifiedScene,
            PerformersListed = PerformersListed + other.PerformersListed,
            PerformersNotAllListed = PerformersNotAllListed || other.PerformersNotAllListed,
            FilesNotRead = FilesNotRead + other.FilesNotRead,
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
