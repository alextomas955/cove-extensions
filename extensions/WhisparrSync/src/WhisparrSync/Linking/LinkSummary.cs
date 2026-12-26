using System.Globalization;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;

namespace WhisparrSync.Linking;

/// <summary>The line a run of linking is reported by.</summary>
/// <remarks>
/// Cove keeps the line in its job list. So it holds counts and names library paths alone: a list of files
/// or folders would grow with the library.
/// </remarks>
internal static class LinkSummary
{
    private const string LeftUnderAnotherRootSentence =
        "Some files were not linked: Whisparr has their scene under a different root folder from "
        + "the files. Nothing was copied.";

    // States that the check was not made, not that nothing was found to hand over. An instance that
    // could not be asked answers the same empty root list as one declaring none, and an import
    // across two roots copies the bytes in full.
    private const string NoRootToCompareSentence =
        "No files were linked: Whisparr has no root folder, so Cove could not check whether an "
        + "import would copy the data.";

    // A scope of new releases only leaves this true of every older scene. The run never adds the entry
    // itself, so that choice stands.
    private const string WithoutAnEntrySentence =
        "Some files were not linked. Whisparr does not have their scenes.";

    // Names no system's settings page: a file reaches this where the library identified its scene
    // in another source, or in none.
    private const string NoIdentifiedSceneSentence =
        "Some files were not linked. Their videos have no ID from the metadata source Whisparr "
        + "uses.";

    // Asks for nothing, because the files are the reader's. A download Cove could not place in the library
    // appears here on every run, which is how a reader finds out about it.
    private const string NamesNotComposedHereSentence =
        "Some files in the folders Whisparr was given were not put there by Cove, so they were "
        + "left alone.";

    // Also said of a file Whisparr gave no answer about.
    private const string FilesNotReadSentence =
        "Some files were not imported: Whisparr gave no quality for them.";

    // Says that nothing was copied, because a reader would otherwise expect a second set of the bytes.
    private const string OnAnotherDeviceSentence =
        "Some files were not linked: they are on a different drive from the studio's or "
        + "performer's folder. Nothing was copied.";

    // Says what a reader gets by running it again, because every cause it covers is Whisparr's answer
    // at that moment: a catalogue it could not send, or a write it did not take.
    private const string PerformersNotAllListedSentence =
        "Cove could not list every performer in Whisparr. The next Link my files run tries again.";

    // Says what to change, because every file of the same owner meets the same refusal.
    private const string LinksRefusedSentence =
        "Some files were not linked: Cove could not create a hard link to them. Give the account "
        + "Cove runs as write access to those files.";

    // A run that did nothing leads with why instead of its counts: zeros read as a clean pass over every
    // folder.
    internal static string Of(LinkRun run)
    {
        var reasons = ReasonsIn(run);
        var didNothing = run.FilesAttached == 0
            && run.FoldersRefused == 0
            && run.FoldersCreated == 0
            && run.Linked == 0
            && run.LinksRemoved == 0
            && run.LinksWaiting == 0
            && run.PerformersListed == 0;
        if (didNothing && reasons.Length > 0)
        {
            return SummaryCounts.AfterASentence(reasons, run.Ending);
        }

        var counts = CountsIn(run);

        return reasons.Length == 0 ? counts : counts + " " + reasons;
    }

    // Linked is a hard link in the tree; imported is Whisparr holding the file against an entry of
    // its own. They are different acts and a run can do either without the other, so they are
    // different figures rather than one word covering both.
    //
    // The imported figure is always stated, because a run that reached the instance and did nothing
    // is itself a fact a reader acts on. Every other figure is left out where it is zero: a row of
    // zeros says nothing and buries the one figure that is not.
    private static string CountsIn(LinkRun run)
    {
        var counts = Figured(
            string.Empty, run.FoldersCreated, "folder created", "folders created");
        counts = Figured(counts, run.Linked, "file linked", "files linked");
        counts += counts.Length == 0 ? string.Empty : ", ";
        counts += string.Create(
            CultureInfo.InvariantCulture, $"{run.FilesAttached:N0} imported by Whisparr");
        counts = Figured(counts, run.FoldersRefused, "folder refused", "folders refused");
        counts = Figured(counts, run.FilesRefused, "not imported", "not imported");
        counts = Figured(counts, run.LinksRemoved, "link removed", "links removed");
        counts = Figured(
            counts, run.LinksWaiting, "waiting for a later job", "waiting for a later job");
        counts = Figured(
            counts,
            run.PerformersListed,
            "performer listed in Whisparr",
            "performers listed in Whisparr");

        return SummaryCounts.Closed(counts, run.Ending);
    }

    // One paragraph, however many sentences the run carries.
    private static string ReasonsIn(LinkRun run)
    {
        var linked = run.FilesAttached > 0 || run.Linked > 0;
        var reasons = Carrying(
            NothingHandedOver(run),
            run.AddressRefusals.Count,
            string.Join(' ', run.AddressRefusals.Select(refusal => SentenceFor(refusal, linked))));

        foreach (var root in run.RootsWithNoTree)
        {
            reasons = Carrying(reasons, 1, NoTreeSentence(root, linked));
        }

        foreach (var libraryPath in run.LibraryPathsWithNoRootFolder)
        {
            reasons = Carrying(
                reasons,
                1,
                RunRefusal.SentenceFor(
                    new Refusal(
                        MonitorRefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: libraryPath)));
        }

        reasons = Carrying(reasons, run.EntriesLeftUnderAnotherRoot, LeftUnderAnotherRootSentence);
        reasons = Carrying(reasons, run.LinksOnAnotherDevice, OnAnotherDeviceSentence);
        reasons = Carrying(reasons, run.LinksRefused, LinksRefusedSentence);
        reasons = Carrying(reasons, run.FilesNotRead, FilesNotReadSentence);
        reasons = Carrying(reasons, run.ScenesWithoutAnEntry, WithoutAnEntrySentence);
        reasons = Carrying(
            reasons, run.PerformersNotAllListed ? 1 : 0, PerformersNotAllListedSentence);

        return Carrying(reasons, run.NamesNotComposedHere, NamesNotComposedHereSentence);
    }

    // One library root, named once. The roots are few and operator-created, and every entity under
    // one that cannot be written inside meets the same refusal.
    //
    // A refusal naming no root speaks for the whole run only where the run linked nothing. Beside a
    // non-zero count it has to be scoped to what it covers, or it contradicts the figure in front
    // of it.
    private static string NoTreeSentence(string coveRoot, bool anythingLinked)
    {
        if (!string.IsNullOrWhiteSpace(coveRoot))
        {
            return "Nothing under " + coveRoot + " was linked: Cove cannot write inside that library "
                + "path.";
        }

        return (anythingLinked ? "Some files were not linked" : "Nothing was linked")
            + ": Cove cannot write inside the library path they are in.";
    }

    // A figure is carried where it is not zero, and reads as one clause among the counts.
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

    // Why nothing reached the instance at all, which is a different fact from a share of a run's
    // files being left out, and is stated before any of those.
    private static string NothingHandedOver(LinkRun run)
    {
        if (run.RootsCouldNotBeRead)
        {
            return NoRootToCompareSentence;
        }

        return run.NoIdentifiedScene ? NoIdentifiedSceneSentence : string.Empty;
    }

    // One library root, named once, with at most one path tried under it. The roots are few and
    // operator-created; the folders under them grow with the library.
    //
    // A refusal naming no root speaks for the whole run only where the run linked nothing. Beside a
    // non-zero count it has to be scoped to the folders it covers, or it contradicts the figure in
    // front of it: a library run links most of its folders and still carries one of these for every
    // root it could not address.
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

    // A sentence is carried where its count is not zero, and the run's reasons read as one
    // paragraph however many of them there are.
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
