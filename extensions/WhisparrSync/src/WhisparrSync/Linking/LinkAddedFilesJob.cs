using WhisparrSync.Adding;
using WhisparrSync.ChangedIds;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Options;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Linking;

internal sealed class LinkAddedFilesJob(
    SetupRecheck setup,
    LinkAiming aiming,
    AddDefaultsResolver adds,
    AddedFilesLinkState state,
    AddedFilesPosition position,
    MovedFiles movedFiles,
    AddedFilesLinking linking)
{
    internal const string JobId = "link-added-files";

    private const string MoreFilesLeft =
        "Cove added more files than one job takes. The job after each later scan takes the next "
        + "ones.";

    private const string AnswerUnread =
        "Whisparr's answer about some scenes could not be read, so the job stopped. The job after "
        + "the next scan tries their files again.";

    internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
    {
        var afterScan = state.TakeScanAsked();
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            NothingChanged(refused, progress);
            return;
        }

        // The user can turn the setting off, or disconnect Whisparr, while the job waits to start.
        if (await position.ReadAsync(ct).ConfigureAwait(false) is not { } after
            || await aiming.AtAsync(checkedAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false)
                is not { } target)
        {
            progress.SetSummary(SetupGate.NothingChangedSentence);
            return;
        }

        var adding = await AddingAsync(target, after, ct).ConfigureAwait(false);
        if (adding.Refusal.Kind is not RefusalKind.None)
        {
            NothingChanged(RunRefusal.SentenceFor(adding.Refusal), progress);
            return;
        }

        // First, because a scene is not added while Whisparr has its file for the scene that the video had
        // before. The job that takes the file from that one adds nothing.
        var moved = adding.Value is null
            ? new MovedFilesRun(new LinkRun(), new LinkRun())
            : await movedFiles.MoveAsync(target, progress, ct).ConfigureAwait(false);
        var run = moved.InASync with { Ending = moved.Whole.Ending };
        AddedFilesLeft? left = null;
        if (run.Ending is RunEnding.Reached)
        {
            (var linked, left) = await linking.RunAsync(target, after, adding.Value, afterScan, progress, ct)
                .ConfigureAwait(false);
            run = run.Plus(linked);
        }

        new RunReport(NewVideoSummary.Of(run, target.Source) + SentenceFor(left))
        {
            // Nobody pressed this job, and the one after the next scan goes on, so a stop does not fail it.
            Unfinished = run.LeftFilesUnlinked
                || left is AddedFilesLeft.UnreadAnswer
                || run.Ending is RunEnding.StoppedAnswering,
        }.End(progress, ct);
    }

    private async Task<Resolved<AddDefaults>> AddingAsync(
        LinkTarget target, LinkAfterScanMark after, CancellationToken ct)
        => after.AddsMissing
            ? (await adds.ReadRunWideAsync(target.Whisparr, ct).ConfigureAwait(false)).Defaults
            : RefusalKind.None;

    // Nobody pressed this job, and the next one takes the same files, so it does not fail.
    private static void NothingChanged(string why, CoreJobProgress progress)
    {
        RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
        progress.SetSummary(SetupGate.NothingChangedSentence + " " + why + " Cove tries again after the next scan.");
    }

    private static string SentenceFor(AddedFilesLeft? left)
        => left switch
        {
            null => string.Empty,
            AddedFilesLeft.MoreFiles => " " + MoreFilesLeft,
            AddedFilesLeft.UnreadAnswer => " " + AnswerUnread,
            _ => throw new ArgumentOutOfRangeException(
                nameof(left), left, "This reason has no sentence written down for it."),
        };
}
