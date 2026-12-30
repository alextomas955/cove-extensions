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

    // Whisparr has no entry for a scene that is on its exclusion list, or that it did not read yet. The
    // run never adds the entry itself.
    private const string WithoutAnEntrySentence =
        "Some files were not linked. Whisparr does not have their scenes.";

    // Names no settings page, because the library may have identified the scene in another source,
    // or in none.
    private const string NoIdentifiedSceneSentence =
        "Some files were not linked. Their videos have no ID from the metadata source Whisparr "
        + "uses.";

    // Asks for nothing, because the files are the user's. A download Cove could not place in the
    // library appears here on every run, which is how the user finds out about it.
    private const string NamesNotComposedHereSentence =
        "Some files in the folders Whisparr was given were not put there by Cove, so they were "
        + "left alone.";

    // Also said of a file Whisparr gave no answer about.
    private const string FilesNotReadSentence =
        "Some files were not imported: Whisparr gave no quality for them.";

    // Says that nothing was copied, because the user would otherwise expect a second copy.
    private const string OnAnotherDeviceSentence =
        "Some files were not linked: they are on a different drive from the top of their library path. "
        + "Nothing was copied.";

    // Asks for another run, because every cause is Whisparr's answer at that moment.
    private const string PerformersNotAllListedSentence =
        "Cove could not list every performer in Whisparr. The next Link my files run tries again.";

    private const string LinksRefusedSentence =
        "Some files were not linked: they are not on disk, or Cove cannot write to them.";

    internal static string Of(LinkRun run)
        => WithDeletedScenes(LinkedIn(run), run, "The next sync tries again.");

    internal static string OfCleanUp(LinkRun run)
    {
        const string triesAgain = "The next Cove scan or library sync tries again.";
        var counts = DeletedFilesIn(string.Empty, run);
        if (counts.Length > 0)
        {
            return WithDeletedScenes(SummaryCounts.Closed(counts, run.Ending), run, triesAgain);
        }

        var scenes = WithDeletedScenes(string.Empty, run, triesAgain);
        return SummaryCounts.AfterASentence(
            scenes.Length == 0 ? "No link to a deleted file was found." : scenes, run.Ending);
    }

    private static string WithDeletedScenes(string line, LinkRun run, string triesAgain)
    {
        line = Carrying(line, run.ScenesUnmonitored, Deleted(run.ScenesUnmonitored, "unmonitored"));
        line = Carrying(line, run.ScenesExcluded, Deleted(run.ScenesExcluded, "excluded"));

        var whose = run.ScenesNotChanged == 1 ? "whose file you deleted" : "whose files you deleted";
        var others = run.ScenesUnmonitored + run.ScenesExcluded > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{run.ScenesNotChanged:N0} more")
            : $"{CountedNoun.Scene.Counted(run.ScenesNotChanged)} {whose}";
        return Carrying(line, run.ScenesNotChanged, $"Whisparr did not change {others}. {triesAgain}");
    }

    private static string Deleted(int scenes, string done)
        => $"{CountedNoun.Scene.Counted(scenes)} {done} because you deleted "
            + (scenes == 1 ? "its file." : "their files.");

    // A run that did nothing leads with why, because zeros read as a clean pass over every folder.
    private static string LinkedIn(LinkRun run)
    {
        var reasons = ReasonsIn(run);
        var didNothing = run.FilesAttached == 0
            && run.ScenesNotConfirmed == 0
            && run.ScenesRefused == 0
            && run.FilesRefused == 0
            && run.FoldersCreated == 0
            && run.Linked == 0
            && DeletedFilesIn(string.Empty, run).Length == 0
            && run.PerformersListed == 0;
        if (didNothing && reasons.Length > 0)
        {
            return SummaryCounts.AfterASentence(reasons, run.Ending);
        }

        var counts = CountsIn(run);

        return reasons.Length == 0 ? counts : counts + " " + reasons;
    }

    // Linked is a hard link in the tree. Imported is a file whose import Whisparr accepted, or that it
    // already had. A run can do either without the other.
    //
    // The imported figure is always stated, also as zero, because the user acts on it. Every other
    // figure is left out where it is zero.
    private static string CountsIn(LinkRun run)
    {
        var counts = Figured(
            string.Empty, run.FoldersCreated, "folder created", "folders created");
        counts = Figured(counts, run.Linked, "file linked", "files linked");
        counts += counts.Length == 0 ? string.Empty : ", ";
        counts += string.Create(
            CultureInfo.InvariantCulture, $"{run.FilesAttached:N0} imported by Whisparr");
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
        counts = Figured(counts, run.FilesRefused, "not imported", "not imported");
        counts = DeletedFilesIn(counts, run);
        counts = Figured(
            counts,
            run.PerformersListed,
            "performer listed in Whisparr",
            "performers listed in Whisparr");

        return SummaryCounts.Closed(counts, run.Ending);
    }

    private static string DeletedFilesIn(string counts, LinkRun run)
    {
        counts = Figured(counts, run.LinksRemoved, "link removed", "links removed");
        return Figured(
            counts, run.LinksWaiting, "waiting for a later job", "waiting for a later job");
    }

    private static string ReasonsIn(LinkRun run)
    {
        var linked = run.FilesAttached > 0 || run.Linked > 0;
        var reasons = Carrying(
            NothingHandedOver(run, linked),
            run.AddressRefusals.Count,
            string.Join(' ', run.AddressRefusals.Select(refusal => SentenceFor(refusal, linked))));

        foreach (var root in run.RootsWithNoTree)
        {
            reasons = Carrying(
                reasons, 1, $"Nothing under {root} was linked: Cove cannot write inside that library path.");
        }

        foreach (var libraryPath in run.LibraryPathsWithNoRootFolder)
        {
            reasons = Carrying(
                reasons,
                1,
                RunRefusal.SentenceFor(
                    new Refusal(
                        RefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: libraryPath)));
        }

        reasons = Carrying(reasons, run.LinksOnAnotherDevice, OnAnotherDeviceSentence);
        reasons = Carrying(reasons, run.LinksRefused, LinksRefusedSentence);
        reasons = Carrying(reasons, run.FilesNotRead, FilesNotReadSentence);
        reasons = Carrying(reasons, run.ScenesWithoutAnEntry, WithoutAnEntrySentence);
        reasons = Carrying(
            reasons, run.PerformersNotAllListed ? 1 : 0, PerformersNotAllListedSentence);

        return Carrying(reasons, run.NamesNotComposedHere, NamesNotComposedHereSentence);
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
    private static string NothingHandedOver(LinkRun run, bool anythingLinked)
    {
        if (run.RootsCouldNotBeRead)
        {
            return (anythingLinked ? "Some files were not linked. " : "No files were linked. ")
                + RootsNotReadSentence;
        }

        return run.NoIdentifiedScene ? NoIdentifiedSceneSentence : string.Empty;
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
            FolderAgreementRefusal.NothingResolved => tried is null
                ? "Whisparr has no file of the right size at any path Cove asked about."
                : "Whisparr has no file of the right size at " + tried + ".",
            FolderAgreementRefusal.MoreThanOneResolved => tried is null
                ? "Whisparr has a file of that size at more than one of the paths Cove asked about."
                : "Whisparr has a file of that size at more than one of the paths Cove asked about, "
                    + "including " + tried + ".",
            FolderAgreementRefusal.InstanceDeclaresNoRoot
                => "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
            FolderAgreementRefusal.NoFileToProbeWith
                => "Cove has not scanned a video in that folder yet. Add one video to it and scan the "
                    + "library.",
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
