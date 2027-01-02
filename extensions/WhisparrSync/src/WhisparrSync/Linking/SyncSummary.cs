using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Refusals;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Linking;

/// <summary>What one run that added scenes and then linked their files did, for the line it ends on.</summary>
internal sealed record SyncSummary(RunEnding Ending, int Added, LinkRun Linked)
{
    private static readonly CountedNoun File = new("file", "files");

    // Scenes that were not sent, and the words for why.
    internal (int Count, string Words) Skipped { get; init; }

    // Studios or performers that the run could not act on, each figure with its noun.
    internal IReadOnlyList<(int Count, string Words)> Entities { get; init; } = [];

    // The ones of them that Whisparr refused.
    internal int EntitiesRefused { get; init; }

    // Scenes whose add Whisparr refused.
    internal int Refused { get; init; }

    // Scenes whose add got no readable answer.
    internal int NotConfirmed { get; init; }

    // Why scenes were not offered to Whisparr, each reason once.
    internal IReadOnlyList<Refusal> NotAddedBecause { get; init; } = [];

    // Why the files were passed over, where they were.
    internal string? NotLinkedBecause { get; init; }

    /// <summary>For the one unit that stands for the scenes and their files.</summary>
    internal JobUnitOutcome Outcome
    {
        get
        {
            if (Refused + NotConfirmed > 0
                || NotAddedBecause.Count > 0
                || NotLinkedBecause is not null
                || Linked.LeftFilesUnlinked
                || (Linked.ScenesWithoutAnEntry > 0 && !LeftScenesOut)
                || Ending is RunEnding.StoppedAnswering)
            {
                return JobUnitOutcome.Failed;
            }

            return Ending is RunEnding.Cancelled
                || Skipped.Count > 0
                || (NothingNew && Entities.Any(figure => figure.Count > 0))
                || Linked.PerformersNotAllListed
                    ? JobUnitOutcome.Skipped
                    : JobUnitOutcome.Succeeded;
        }
    }

    private int AllRefused => Refused + Linked.ScenesRefused + Linked.FilesRefused;

    private int AllNotConfirmed => NotConfirmed + Linked.ScenesNotConfirmed;

    private bool NothingNew => Added + Linked.FilesGiven == 0;

    private bool LeftScenesOut => Skipped.Count + Refused + NotConfirmed + NotAddedBecause.Count > 0;

    private bool WasAllThere
        => Ending is RunEnding.Reached
            && NothingNew
            && !LeftScenesOut
            && Entities.All(figure => figure.Count == 0)
            && NotLinkedBecause is null
            && Linked is
            { LeftFilesUnlinked: false, ScenesMoved: 0, ScenesWithoutAnEntry: 0 };

    /// <summary>
    /// The figures, then each reason on a line of its own. The page draws the lines apart, and Cove's
    /// list of jobs shows a line break as a space.
    /// </summary>
    public override string ToString()
    {
        List<string> lines = [SummaryCounts.WithWhereTheReasonIs(Figures(), AllRefused + EntitiesRefused, Ending)];
        if (Ending is not RunEnding.StoppedAnswering)
        {
            lines.AddRange(NotAddedBecause
                .Where(refusal => !LinkingSaysTheSameOf(refusal))
                .Select(RunRefusal.SentenceFor));
        }

        if (Ending is RunEnding.Reached && NotLinkedBecause is { } because)
        {
            lines.Add(LinkAiming.NothingLinked + " " + because);
        }

        // The figures already count the scenes that Whisparr has no entry for and the videos with no ID.
        lines.AddRange(LinkSummary.ReasonsIn(
            Linked with
            {
                NoIdentifiedScene = false,
                ScenesWithoutAnEntry = LeftScenesOut ? 0 : Linked.ScenesWithoutAnEntry,
            }));
        return string.Join('\n', lines);
    }

    // Of a library path that Whisparr does not see, only the causes that the user fixes at the same place.
    private bool LinkingSaysTheSameOf(Refusal refusal)
        => refusal.Kind is RefusalKind.NoAgreedRootForThisEntity
            ? Linked.AddressRefusals.Any(notLinked => notLinked.Refusal
                is FolderAgreementRefusal.NothingResolved or FolderAgreementRefusal.MoreThanOneResolved)
            : Linked.LibraryPathsWithNoRootFolder.Contains(refusal.LibraryPath);

    private string Figures()
    {
        var performers = (Linked.PerformersListed, LinkSummary.ListedPerformer.For(Linked.PerformersListed));
        if (WasAllThere)
        {
            return SummaryCounts.WithOthers("Whisparr already has all your scenes and files.", Ending, performers);
        }

        // Whisparr can have done the work that it did not confirm, so that line keeps its zero.
        var changedNothing = NothingNew && AllNotConfirmed == 0;
        var namesScenes = changedNothing || Entities.Count > 0;

        // An added scene also moves, to the folder of its file, so a move is stated only on its own.
        (int, string)[] others =
        [
            OfScenes(NothingNew ? Linked.ScenesMoved : 0, "moved to another folder"),
            OfScenes(Skipped.Count, Skipped.Words),
            Linked.FilesRefused > 0
                ? (AllRefused, SummaryCounts.RefusedByWhisparr)
                : OfScenes(AllRefused, SummaryCounts.RefusedByWhisparr),
            OfScenes(AllNotConfirmed, SummaryCounts.NotConfirmed),
            .. Entities,
            performers,
        ];

        return changedNothing
            ? SummaryCounts.WithOthers("Nothing was added.", Ending, others)
            : SummaryCounts.Closed(
                SummaryCounts.Figures(
                [
                    (Added, CountedNoun.Scene.For(Added) + " added"),
                    (Linked.FilesGiven, File.For(Linked.FilesGiven) + " linked"),
                    .. others,
                ]),
                Ending);

        (int, string) OfScenes(int count, string words)
            => (count, namesScenes ? CountedNoun.Scene.For(count) + " " + words : words);
    }
}
