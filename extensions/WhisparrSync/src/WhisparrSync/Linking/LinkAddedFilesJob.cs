using Cove.Plugins;
using WhisparrSync.Addressing;
using WhisparrSync.Jobs;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Linking;

/// <summary>Links the files Cove added since the last such job.</summary>
internal sealed class LinkAddedFilesJob(
    SetupRecheck setup,
    LinkAiming aiming,
    AddedFilesLinkState state,
    AddedFilesPosition position,
    AddedFilesLinking linking,
    IExtensionServiceScopeFactory scopes)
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
            // Nobody pressed this job, and the next one takes the same files, so it does not fail.
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
            progress.SetSummary(SetupGate.NothingChangedSentence + " " + refused);
            return;
        }

        var (run, left) = await position.ReadAsync(ct).ConfigureAwait(false) is { } after
            && await aiming.AtAsync(checkedAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false)
                is { } target
                ? await linking.RunAsync(target, after, afterScan, ct).ConfigureAwait(false)
                : (new LinkRun(), null);

        await OutboundRefusalProjector.RecordAsync(scopes, run.AddressRefusals).ConfigureAwait(false);

        new RunReport(LinkSummary.Of(run) + SentenceFor(left))
        {
            Unfinished = run.LeftFilesUnlinked || left is AddedFilesLeft.UnreadAnswer,
        }.End(progress, ct);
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
