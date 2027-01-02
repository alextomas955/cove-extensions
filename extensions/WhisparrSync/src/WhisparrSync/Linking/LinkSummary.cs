using System.Globalization;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;

namespace WhisparrSync.Linking;

/// <summary>
/// Cove keeps this line in its job list, so it holds counts and names only library paths.
/// </summary>
internal static class LinkSummary
{
    private const string RootsNotReadSentence = "Cove could not read Whisparr's root folders.";

    private const string SomeNotLinkedBecause = "Some files were not linked, because ";

    // Names no settings page, because the library may have identified the scene in another source,
    // or in none.
    private const string NoIdentifiedSceneSentence =
        SomeNotLinkedBecause + "their videos have no ID from the metadata source Whisparr uses.";

    // Asks for another run, because every cause is Whisparr's answer at that moment.
    private const string PerformersNotAllListedSentence =
        "Cove could not list every performer in Whisparr. Select Sync my scenes to try again.";

    // One that a video had before its ID changed.
    private static readonly CountedNoun OldScene = new("old scene", "old scenes");

    internal static CountedNoun ListedPerformer { get; }
        = new("performer now shown in Whisparr", "performers now shown in Whisparr");

    // The settings page lists the library paths that Cove did not find, each with a field for its path.
    private const string EnterThePath = " Enter the folder's path in Settings → Extensions → Whisparr Sync.";

    internal const string NextScanOrSync = "The next Cove scan or library sync tries again.";

    internal static string Of(LinkRun run)
        => WithChangedScenes(LinkedIn(run), run);

    internal static string OfMovedFiles(LinkRun run)
        => run.OldScenes + run.ScenesOutOfReach + run.MoviesOutOfReach == 0 && LinkedNothing(run) && ReasonsIn(run).Length == 0
            ? SummaryCounts.AfterASentence("No file had to change.", run.Ending)
            : WithOldScenes(LinkedIn(run), run, NextScanOrSync);

    internal static string OfCleanUp(LinkRun run)
    {
        var scenes = WithDeletedScenes(string.Empty, run, NextScanOrSync);
        return SummaryCounts.AfterASentence(
            scenes.Length == 0 ? "No scene or movie had to change." : scenes, run.Ending);
    }

    private static string WithChangedScenes(string line, LinkRun run)
    {
        const string triesAgain = "The next sync tries again.";
        return WithOldScenes(WithDeletedScenes(line, run, triesAgain), run, triesAgain);
    }

    private static string WithDeletedScenes(string line, LinkRun run, string triesAgain)
    {
        line = WithDeleted(line, run.ScenesUnmonitored, run.MoviesUnmonitored, "unmonitored");
        line = WithDeleted(line, run.ScenesExcluded, run.MoviesExcluded, "excluded");

        var changedScenes = run.ScenesUnmonitored + run.ScenesExcluded;
        var changedMovies = run.MoviesUnmonitored + run.MoviesExcluded;
        var ofOneKind = changedMovies + run.MoviesNotChanged == 0 || changedScenes + run.ScenesNotChanged == 0;
        var whose = run.NotChanged == 1 ? "whose file you deleted" : "whose files you deleted";
        var others = ofOneKind && changedScenes + changedMovies > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{run.NotChanged:N0} more")
            : $"{ScenesAndMovies(run.ScenesNotChanged, run.MoviesNotChanged)} {whose}";
        return Carrying(line, run.NotChanged, $"Whisparr did not change {others}. {triesAgain}");
    }

    private static string WithDeleted(string line, int scenes, int movies, string done)
        => Carrying(
            line,
            scenes + movies,
            $"{ScenesAndMovies(scenes, movies)} {done} because you deleted "
                + (scenes + movies == 1 ? "its file." : "their files."));

    private static string ScenesAndMovies(int scenes, int movies)
        => (scenes, movies) switch
        {
            (_, 0) => CountedNoun.Scene.Counted(scenes),
            (0, _) => CountedNoun.Movie.Counted(movies),
            _ => $"{CountedNoun.Scene.Counted(scenes)} and {CountedNoun.Movie.Counted(movies)}",
        };

    internal static string WithOldScenes(string line, LinkRun run, string triesAgain)
    {
        var whose = run.OldScenesUnmonitored == 1 ? "its video has" : "their videos have";
        var outOfReach = run.ScenesOutOfReach + run.MoviesOutOfReach;
        line = Carrying(
            line,
            run.OldScenesUnmonitored,
            $"{CountedNoun.Scene.Counted(run.OldScenesUnmonitored)} unmonitored because {whose} another ID now.");
        line = Carrying(
            line,
            outOfReach,
            $"{ScenesAndMovies(run.ScenesOutOfReach, run.MoviesOutOfReach)} unmonitored because Whisparr cannot use "
                + (outOfReach == 1 ? "its file where it is now." : "their files where they are now."));
        return Carrying(
            line,
            run.OldScenesLeft,
            $"Whisparr can still have a file for {OldScene.Counted(run.OldScenesLeft)}. {triesAgain}");
    }

    // A run that linked nothing leads with why, because zeros read as a clean pass over every folder.
    private static string LinkedIn(LinkRun run)
    {
        var reasons = string.Join(' ', ReasonsIn(run));
        if (LinkedNothing(run) && reasons.Length > 0)
        {
            return SummaryCounts.AfterASentence(reasons, run.Ending);
        }

        var counts = CountsIn(run);

        return reasons.Length == 0 ? counts : counts + " " + reasons;
    }

    private static bool LinkedNothing(LinkRun run)
        => run.FilesAttached == 0
            && run.ScenesNotConfirmed == 0
            && run.ScenesRefused == 0
            && run.MoviesNotConfirmed == 0
            && run.FilesRefused == 0
            && run.PerformersListed == 0;

    // A linked file is one whose import Whisparr accepted, or that it already had. That figure is always
    // stated, also as zero, because the user acts on it. Every other figure is left out where it is zero.
    private static string CountsIn(LinkRun run)
    {
        var counts = string.Create(
            CultureInfo.InvariantCulture,
            $"{run.FilesAttached:N0} {(run.FilesAttached == 1 ? "file" : "files")} linked");
        counts = Figured(
            counts,
            run.ScenesRefused,
            "scene " + SummaryCounts.RefusedByWhisparr,
            "scenes " + SummaryCounts.RefusedByWhisparr);
        counts = Figured(
            counts,
            run.ScenesNotConfirmed,
            "scene " + SummaryCounts.NotConfirmed,
            "scenes " + SummaryCounts.NotConfirmed);
        counts = Figured(
            counts,
            run.MoviesNotConfirmed,
            "movie " + SummaryCounts.NotConfirmed,
            "movies " + SummaryCounts.NotConfirmed);
        counts = Figured(
            counts,
            run.FilesRefused,
            "file " + SummaryCounts.RefusedByWhisparr,
            "files " + SummaryCounts.RefusedByWhisparr);
        counts = Figured(
            counts,
            run.PerformersListed,
            ListedPerformer.One,
            ListedPerformer.Many);

        return SummaryCounts.Closed(counts, run.Ending);
    }

    /// <summary>
    /// Why files were not linked, and then what else was left undone, each as the sentences of one line.
    /// </summary>
    internal static string[] ReasonsIn(LinkRun run)
    {
        var linked = run.FilesAttached > 0;

        return
        [
            .. NothingHandedOver(run, linked) is { } nothing ? [nothing] : Array.Empty<string>(),
            .. run.AddressRefusals.Select(refusal => SentenceFor(refusal, linked)),
            .. run.LibraryPathsWithNoRootFolder.Select(libraryPath => RunRefusal.SentenceFor(
                new Refusal(RefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: libraryPath))),
            .. SomeNotLinked(run) is { } some ? [some] : Array.Empty<string>(),
            .. run.PerformersNotAllListed ? [PerformersNotAllListedSentence] : Array.Empty<string>(),
        ];
    }

    // It states no numbers, because a run over several studios or performers can count one file twice.
    private static string? SomeNotLinked(LinkRun run)
    {
        (int Files, string Reason)[] all =
        [
            (run.FilesNotOnDisk, "they are not on disk"),
            (run.FilesInARootFolder, "they are directly in a Whisparr root folder"),
            (run.FilesOfOldScenes, "Whisparr still has them for their video's old scene"),

            // Also said of a file Whisparr gave no answer about.
            (run.FilesNotRead, "Whisparr gave no quality for them"),

            // Whisparr has no entry for a scene that is on its exclusion list, or that it did not read
            // yet. The run never adds the entry itself.
            (run.ScenesWithoutAnEntry, "Whisparr does not have their scenes"),
        ];
        string[] stated = [.. all.Where(reason => reason.Files > 0).Select(reason => reason.Reason)];
        if (stated.Length == 0)
        {
            return null;
        }

        var because = stated switch
        {
            [var only] => only,
            [var first, var second] => $"{first} or {second}",
            _ => $"{string.Join(", ", stated[..^1])}, or {stated[^1]}",
        };
        return SomeNotLinkedBecause + because + "."
            + (run.FilesInARootFolder > 0 ? " Move the files in a root folder into a subfolder." : string.Empty);
    }

    private static string Figured(string counts, int figure, string one, string many)
    {
        if (figure == 0)
        {
            return counts;
        }

        var clause = string.Create(
            CultureInfo.InvariantCulture, $"{figure:N0} {(figure == 1 ? one : many)}");

        return counts.Length == 0 ? clause : counts + ", " + clause;
    }

    // Why nothing reached Whisparr at all, stated before any reason for part of the files. In a run
    // over several studios the root folders can be read for one and not for the next.
    private static string? NothingHandedOver(LinkRun run, bool anythingLinked)
    {
        if (run.RootsCouldNotBeRead)
        {
            return (anythingLinked ? "Some files were not linked. " : "No files were linked. ")
                + RootsNotReadSentence;
        }

        return run.NoIdentifiedScene ? NoIdentifiedSceneSentence : null;
    }

    // At most one tried path for each library root.
    //
    // A refusal naming no root speaks for the whole run only where the run linked nothing. Beside a
    // count that is not zero it would contradict it, so it is scoped to the folders it covers.
    private static string SentenceFor(FolderAddressRefusal refusal, bool anythingLinked)
    {
        if (!string.IsNullOrWhiteSpace(refusal.CoveRoot))
        {
            return "Nothing under " + refusal.CoveRoot + " was linked: "
                + Because(refusal.Refusal, refusal.Tried.Count > 0 ? refusal.Tried[0] : null);
        }

        var opening = anythingLinked
            ? "Some folders were not linked"
            : "Nothing was linked";

        return opening + ": "
            + Because(refusal.Refusal, refusal.Tried.Count > 0 ? refusal.Tried[0] : null);
    }

    private static string Carrying(string reasons, int counted, string sentence)
    {
        if (counted == 0)
        {
            return reasons;
        }

        return reasons.Length == 0 ? sentence : reasons + " " + sentence;
    }

    private static string Because(FolderAgreementRefusal refusal, string? tried)
        => refusal switch
        {
            FolderAgreementRefusal.NothingResolved => "Cove did not find this folder in Whisparr."
                + (tried is null ? string.Empty : $" It looked for {tried}.")
                + EnterThePath,
            FolderAgreementRefusal.MoreThanOneResolved
                => "Cove found this folder at more than one path in Whisparr." + EnterThePath,
            FolderAgreementRefusal.InstanceDeclaresNoRoot
                => "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
            FolderAgreementRefusal.NoFileToProbeWith
                => "Cove has not scanned a video in that folder yet. Add one video to it and scan the "
                    + "library.",
            FolderAgreementRefusal.NoFileOnDisk
                => "Cove cannot find its newest videos on disk. Connect the drive. If the videos are gone, add one "
                    + "video and scan the library. Then run this again.",
            FolderAgreementRefusal.ProbeCouldNotBeRead => tried is null
                ? "Cove could not read Whisparr's answer."
                : "Cove could not read Whisparr's answer about " + tried + ".",
            FolderAgreementRefusal.FolderUnderNoLibraryRoot
                => "These folders are not in a Cove library path.",
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal),
                refusal,
                "This refusal has no sentence written down for it."),
        };
}
