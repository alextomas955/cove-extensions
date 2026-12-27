using Cove.Plugins;
using WhisparrSync.Addressing;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync.Linking;

// One scene to hand over. With a file row named, that file alone is linked and imported, in the
// library path it is in.
internal sealed record SceneToLink(int CoveId, string RemoteId, int? FileId);

/// <summary>Links the files of the scenes a job names.</summary>
internal sealed class SceneLinking(
    SetupRecheck setup,
    LinkAiming aiming,
    ReportedRootPort reportedRoots,
    LibraryCardIdentityPort cards,
    SceneHandOver scenes,
    IExtensionServiceScopeFactory scopes)
{
    // Answers why where a setup check failed and nothing was sent, and null otherwise.
    //
    // answered is told each scene Whisparr's answers settled, and whether Whisparr took its files or
    // already records them. A scene it is not told of can be tried again. It is told while the run goes,
    // so a run that ends in an error has still told what it settled.
    internal async Task<string?> RunAsync(
        IReadOnlyList<SceneToLink> linking,
        Action<SceneToLink, bool> answered,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            var notReady = SetupGate.NothingChangedSentence + " " + refused;
            RunReport.ReportLinking(progress, JobUnitOutcome.Failed);
            progress.SetSummary(notReady);
            return notReady;
        }

        var target = await aiming.AtAsync(checkedAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false);
        var run = target is null
            ? new LinkRun()
            : await LinkEachAsync(target, linking, answered, ct).ConfigureAwait(false);

        await OutboundRefusalProjector.RecordAsync(scopes, run.AddressRefusals).ConfigureAwait(false);

        // The reader named these scenes, so one Whisparr has no entry for is work left undone. An
        // entity's run passes over such scenes, because its scope can leave them out on purpose.
        new RunReport(LinkSummary.Of(run), run.Ending)
        {
            Unfinished = run.LeftFilesUnlinked || run.ScenesWithoutAnEntry > 0,
        }.End(progress, ct);

        return null;
    }

    private async Task<LinkRun> LinkEachAsync(
        LinkTarget target,
        IReadOnlyList<SceneToLink> linking,
        Action<SceneToLink, bool> answered,
        CancellationToken ct)
    {
        if (await reportedRoots.ReadAsync(ct).ConfigureAwait(false) is not { } instanceRoots)
        {
            return LinkRun.RootsUnread;
        }

        var total = new LinkTally();
        foreach (var scene in linking)
        {
            var pass = new LinkPass(target, instanceRoots, new LinkTally());
            bool isAnswered;
            try
            {
                target.Whisparr.Unanswered.ThrowIfStopped();
                isAnswered = await LinkAsync(pass, scene, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                total.Add(pass.Tally.Total);
                return total.Total with { Ending = RunEnding.Cancelled };
            }
            catch (WhisparrStoppedAnsweringException)
            {
                return total.Total with { Ending = RunEnding.StoppedAnswering };
            }

            total.Add(pass.Tally.Total);
            if (isAnswered)
            {
                answered(scene, pass.Tally.Total is { FilesAttached: > 0, FilesRefused: 0 });
            }
        }

        return total.Total;
    }

    // False where Whisparr gave no answer that says what it did with the scene. A scene that names no file
    // is placed by the folder its first file is in, as an entity's run places it. A file or a scene that
    // left the library is settled: there is nothing to link.
    private async Task<bool> LinkAsync(LinkPass pass, SceneToLink scene, CancellationToken ct)
    {
        string? onlyFile = null;
        string? folder;
        if (scene.FileId is { } fileId)
        {
            var file = await cards.PlaceOfFileAsync(scene.CoveId, fileId, ct).ConfigureAwait(false);
            folder = file?.Folder;
            onlyFile = file?.Path;
        }
        else
        {
            folder = await cards.FolderOfAsync(scene.CoveId, ct).ConfigureAwait(false);
        }

        return folder is null
            || await scenes.HandOverAsync(pass, folder, scene.RemoteId, onlyFile, ct).ConfigureAwait(false)
                is null;
    }
}
